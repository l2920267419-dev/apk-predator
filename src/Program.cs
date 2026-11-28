using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("APK Predator")]
[assembly: AssemblyProduct("APK Predator")]
[assembly: AssemblyDescription("APK Predator - apkeep GUI")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyVersion("8.0.0.0")]
[assembly: AssemblyFileVersion("8.0.0.0")]

namespace ApkPredatorGui
{
    internal static class Program
    {
        internal const string ApkResourceName = "apkeep.exe";
        internal const string AdbResourceName = "adb.exe";
        internal const string AdbApiResourceName = "AdbWinApi.dll";
        internal const string AdbUsbResourceName = "AdbWinUsbApi.dll";
        internal const string RegPath = @"Software\APK Predator";

        [STAThread]
        private static int Main(string[] args)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch { }

            if (args.Length > 0 && args[0] == "--selftest")
            {
                return SelfTest();
            }

            try { NativeMethods.SetProcessDPIAware(); }
            catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length > 0 && args[0] == "--emulators")
            {
                bool zh = true;
                try { zh = !string.Equals(MainForm.ReadConfig("ui_lang.txt"), "en", StringComparison.OrdinalIgnoreCase); }
                catch { }
                Application.Run(new EmulatorDownloadDialog(zh));
                return 0;
            }

            if (args.Length > 1 && args[0] == "--versions")
            {
                bool zh = true;
                try { zh = !string.Equals(MainForm.ReadConfig("ui_lang.txt"), "en", StringComparison.OrdinalIgnoreCase); }
                catch { }
                Application.Run(new VersionDialog(EnsureApkeep(), args[1], args[1], "apk-pure", zh));
                return 0;
            }

            Application.Run(new MainForm());
            return 0;
        }

        private static string dataDir;

        internal static string DataDir
        {
            get
            {
                if (dataDir == null)
                {
                    string dir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ApkPredatorGui");
                    Directory.CreateDirectory(dir);
                    dataDir = dir;
                }
                return dataDir;
            }
        }

        internal static string EnsureApkeep()
        {
            string target = Path.Combine(DataDir, "apkeep.exe");
            string result = ExtractResource(ApkResourceName, target);
            if (result == null)
                throw new InvalidOperationException("内置的 apkeep.exe 资源缺失，请重新编译。");
            return result;
        }

        internal static string EnsureBuiltinAdb()
        {
            try
            {
                string dir = Path.Combine(DataDir, "platform-tools");
                Directory.CreateDirectory(dir);
                string adb = ExtractResource(AdbResourceName, Path.Combine(dir, "adb.exe"));
                if (adb == null) return null;
                if (ExtractResource(AdbApiResourceName, Path.Combine(dir, "AdbWinApi.dll")) == null) return null;
                if (ExtractResource(AdbUsbResourceName, Path.Combine(dir, "AdbWinUsbApi.dll")) == null) return null;
                return adb;
            }
            catch { return null; }
        }

        private static string ExtractResource(string resourceName, string target)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null) return null;
                if (File.Exists(target))
                {
                    try
                    {
                        if (new FileInfo(target).Length == s.Length) return target;
                    }
                    catch { }
                }
                string tmp = target + ".tmp";
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    s.CopyTo(fs);
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(tmp, target);
            }
            return target;
        }

        private static int SelfTest()
        {
            string log = Path.Combine(Path.GetTempPath(), "apkdl_selftest.txt");
            try
            {
                string exe = EnsureApkeep();
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--version");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    File.WriteAllText(log,
                        "exe=" + exe + Environment.NewLine +
                        "exit=" + p.ExitCode + Environment.NewLine + o + e,
                        Encoding.UTF8);
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, ex.ToString(), Encoding.UTF8);
                return 99;
            }
        }
    }

    /// <summary>四个抓取源、下载器和界面共用的常量与小工具，避免同一段逻辑写多份。</summary>
    internal static class Shared
    {
        internal const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";

        internal static HttpClient CreateHttpClient(TimeSpan timeout)
        {
            HttpClientHandler handler = new HttpClientHandler();
            try
            {
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            }
            catch { }
            HttpClient client = new HttpClient(handler);
            client.Timeout = timeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8");
            return client;
        }

        /// <summary>取出 AggregateException 里的真实异常。</summary>
        internal static Exception Unwrap(Exception ex)
        {
            AggregateException ae = ex as AggregateException;
            if (ae != null && ae.InnerExceptions.Count > 0) return ae.InnerExceptions[0];
            return ex;
        }

        /// <summary>还原 JSON/JS 字符串里的转义。</summary>
        internal static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s;
            return s.Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        /// <summary>压成单行并按最大长度截断。</summary>
        internal static string Shorten(string s, int max)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        /// <summary>支持的安装包扩展名；不支持时返回空串。</summary>
        internal static string PackageExt(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return (ext == ".apk" || ext == ".xapk" || ext == ".apks") ? ext : "";
        }

        internal static bool IsPackageFile(string path)
        {
            return PackageExt(path).Length > 0;
        }

        /// <summary>下载结果是否是可读的 ZIP 容器（apk / xapk / apks 都是 ZIP）。</summary>
        internal static bool IsValidArchive(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                if (new FileInfo(path).Length < 22) return false;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, true))
                {
                    return zip.Entries.Count > 0;
                }
            }
            catch { return false; }
        }

        internal static string SourceLabel(string key)
        {
            if (key == "apk-pure") return "APKPure";
            if (key == "f-droid") return "F-Droid";
            return "Google Play";
        }

        /// <summary>把回车键接到指定动作上，对话框的列表和输入框都复用这一套。</summary>
        internal static void OnEnterKey(Control control, Action action)
        {
            control.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                action();
            };
        }
    }

    /// <summary>四个对话框共用的深色标题栏 / 列表主题设置。</summary>
    internal static class DialogChrome
    {
        internal static void Apply(Form form, Control list)
        {
            try
            {
                int dark = Theme.Light ? 0 : 1;
                NativeMethods.DwmSetWindowAttribute(form.Handle, 20, ref dark, 4);
                int caption = Theme.Light ? 0x00FFFFFF : 0x00010101;
                NativeMethods.DwmSetWindowAttribute(form.Handle, 35, ref caption, 4);
                int captionText = Theme.Light ? 0x00000000 : 0x00FFFFFF;
                NativeMethods.DwmSetWindowAttribute(form.Handle, 36, ref captionText, 4);
                NativeMethods.SetWindowTheme(list.Handle,
                    Theme.Light ? "Explorer" : "DarkMode_Explorer", null);
            }
            catch { }
        }
    }

    internal sealed class SearchHit
    {
        public string Name;
        public string Package;
    }

    internal sealed class VersionFetchResult
    {
        public readonly List<string> Versions = new List<string>();
        public string Error;
    }

    internal static class AppSearch
    {
        private static HttpClient client;
        private static readonly object clientLock = new object();

        private static HttpClient Client
        {
            get
            {
                lock (clientLock)
                {
                    if (client == null) client = Shared.CreateHttpClient(TimeSpan.FromSeconds(10));
                    return client;
                }
            }
        }

        private static readonly Dictionary<string, CacheEntry> cache =
            new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object cacheLock = new object();
        private const int CacheSeconds = 600;

        private sealed class CacheEntry
        {
            public List<SearchHit> Hits;
            public DateTime At;
        }

        public static void Warmup()
        {
            Task.Factory.StartNew(delegate { WarmHost("https://sj.qq.com/"); });
            Task.Factory.StartNew(delegate { WarmHost("https://play.google.com/"); });
        }

        private static void WarmHost(string url)
        {
            try
            {
                using (HttpResponseMessage r = Client.GetAsync(
                    url, HttpCompletionOption.ResponseHeadersRead).Result)
                {
                }
            }
            catch { }
        }

        public static List<SearchHit> Search(string query, bool zh, Action<List<SearchHit>> onPartial)
        {
            string q = (query ?? "").Trim();
            if (q.Length == 0) return new List<SearchHit>();

            string key = q.ToLowerInvariant() + "|" + (zh ? "zh" : "en");
            lock (cacheLock)
            {
                CacheEntry hit;
                if (cache.TryGetValue(key, out hit) &&
                    (DateTime.UtcNow - hit.At).TotalSeconds < CacheSeconds)
                {
                    return new List<SearchHit>(hit.Hits);
                }
            }

            bool cjk = Regex.IsMatch(q, "[\u4e00-\u9fa5]");
            List<Func<List<SearchHit>>> sources = new List<Func<List<SearchHit>>>();
            if (cjk)
            {
                sources.Add(delegate { return SearchYyb(q); });
                sources.Add(delegate { return SearchWandoujia(q); });
                sources.Add(delegate { return SearchAptoide(q); });
                sources.Add(delegate { return SearchPlay(q, zh); });
            }
            else
            {
                sources.Add(delegate { return SearchPlay(q, zh); });
                sources.Add(delegate { return SearchAptoide(q); });
                sources.Add(delegate { return SearchYyb(q); });
                sources.Add(delegate { return SearchWandoujia(q); });
            }

            int count = sources.Count;
            Task<List<SearchHit>>[] tasks = new Task<List<SearchHit>>[count];
            for (int i = 0; i < count; i++)
            {
                Func<List<SearchHit>> fn = sources[i];
                tasks[i] = Task.Factory.StartNew(delegate { return fn(); });
            }

            List<SearchHit>[] parts = new List<SearchHit>[count];
            Exception[] errors = new Exception[count];
            List<Task<List<SearchHit>>> remaining = new List<Task<List<SearchHit>>>();
            for (int i = 0; i < count; i++) remaining.Add(tasks[i]);

            int deadline = Environment.TickCount + 7000;
            bool sentPartial = false;
            while (remaining.Count > 0)
            {
                int left = deadline - Environment.TickCount;
                if (left <= 0) break;
                Task<Task<List<SearchHit>>> anyTask = Task.WhenAny(remaining);
                if (!anyTask.Wait(left)) break;
                Task<List<SearchHit>> done = anyTask.Result;
                remaining.Remove(done);
                int idx = Array.IndexOf(tasks, done);
                if (idx < 0) continue;
                try { parts[idx] = done.Result; }
                catch (Exception ex) { errors[idx] = Shared.Unwrap(ex); }

                if (onPartial != null && !sentPartial && parts[0] != null)
                {
                    List<SearchHit> partial = Merge(parts);
                    if (partial.Count >= 3)
                    {
                        sentPartial = true;
                        try { onPartial(partial); } catch { }
                    }
                }
            }

            List<SearchHit> merged = Merge(parts);
            if (merged.Count == 0)
            {
                Exception firstError = null;
                for (int i = 0; i < count; i++)
                {
                    if (errors[i] != null) { firstError = errors[i]; break; }
                }
                if (firstError != null)
                    throw new Exception("Search failed: " + firstError.Message);
            }

            if (merged.Count > 0)
            {
                lock (cacheLock)
                {
                    if (cache.Count >= 80) cache.Clear();
                    cache[key] = new CacheEntry
                    {
                        Hits = new List<SearchHit>(merged),
                        At = DateTime.UtcNow
                    };
                }
            }
            return merged;
        }

        private static List<SearchHit> Merge(List<SearchHit>[] parts)
        {
            List<SearchHit> merged = new List<SearchHit>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const int perSource = 12;
            for (int s = 0; s < parts.Length && merged.Count < 30; s++)
            {
                if (parts[s] == null) continue;
                int taken = 0;
                for (int i = 0; i < parts[s].Count && taken < perSource && merged.Count < 30; i++)
                {
                    int before = merged.Count;
                    AddHit(merged, seen, parts[s][i]);
                    if (merged.Count > before) taken++;
                }
            }
            return merged;
        }

        private static void AddHit(List<SearchHit> list, HashSet<string> seen, SearchHit hit)
        {
            if (list.Count >= 30 || hit == null || string.IsNullOrEmpty(hit.Package)) return;
            if (seen.Add(hit.Package)) list.Add(hit);
        }

        private static List<SearchHit> SearchPlay(string query, bool zh)
        {
            string hl = zh ? "zh-CN" : "en-US";
            string url = "https://play.google.com/store/search?q=" + Uri.EscapeDataString(query) +
                         "&c=apps&hl=" + hl + "&gl=US";
            string html = HttpGet(url);

            List<string> order = new List<string>();
            Dictionary<string, string> names =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            Regex rx = new Regex("<a[^>]*href=\"/store/apps/details\\?id=([A-Za-z0-9_.]+)\"[^>]*>");
            foreach (Match m in rx.Matches(html))
            {
                string pkg = m.Groups[1].Value;
                if (!names.ContainsKey(pkg))
                {
                    names[pkg] = "";
                    order.Add(pkg);
                }

                string name = "";
                Match nm = Regex.Match(m.Value, "aria-label=\"([^\"]*)\"");
                if (nm.Success) name = WebUtility.HtmlDecode(nm.Groups[1].Value).Trim();
                if (name.Length == 0)
                {
                    int len = Math.Min(4000, html.Length - m.Index);
                    string window = html.Substring(m.Index, len);
                    Match tm = Regex.Match(window, "class=\"vWM94c\">([^<]*)<");
                    if (!tm.Success) tm = Regex.Match(window, "class=\"LbQbAe\">([^<]*)<");
                    if (!tm.Success) tm = Regex.Match(window, "class=\"DdYX5\">([^<]*)<");
                    if (tm.Success) name = WebUtility.HtmlDecode(tm.Groups[1].Value).Trim();
                }
                if (name.Length > 0 && (names[pkg].Length == 0 || names[pkg] == pkg))
                {
                    names[pkg] = name;
                }
                if (order.Count >= 60) break;
            }

            List<SearchHit> list = new List<SearchHit>();
            for (int i = 0; i < order.Count && list.Count < 25; i++)
            {
                string pkg = order[i];
                string name = names[pkg];
                if (name.Length == 0) name = pkg;
                list.Add(new SearchHit { Name = name, Package = pkg });
            }
            return list;
        }

        private static List<SearchHit> SearchYyb(string query)
        {
            string url = "https://sj.qq.com/search?q=" + Uri.EscapeDataString(query);
            string html = HttpGet(url);

            List<string> order = new List<string>();
            Dictionary<string, string> names =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            Regex href = new Regex("href=\"/appdetail/([A-Za-z0-9_.]+)\"");
            foreach (Match m in href.Matches(html))
            {
                string pkg = m.Groups[1].Value;
                if (!names.ContainsKey(pkg))
                {
                    names[pkg] = "";
                    order.Add(pkg);
                }

                string name = "";
                int preStart = Math.Max(0, m.Index - 900);
                string pre = html.Substring(preStart, m.Index - preStart);
                MatchCollection aps = Regex.Matches(pre, "appname=([^&\"]+)");
                if (aps.Count > 0)
                {
                    string encoded = aps[aps.Count - 1].Groups[1].Value;
                    try { name = Uri.UnescapeDataString(encoded); }
                    catch { name = encoded; }
                    name = WebUtility.HtmlDecode(name).Trim();
                }
                if (name.Length == 0)
                {
                    int len = Math.Min(2400, html.Length - m.Index);
                    string window = html.Substring(m.Index, len);
                    Match tm = Regex.Match(window, "<div title=\"([^\"]*)\" class=\"GameCard_name");
                    if (!tm.Success) tm = Regex.Match(window, "<p title=\"([^\"]*)\" class=\"SimpleGameCard_name");
                    if (!tm.Success) tm = Regex.Match(window, "<p title=\"([^\"]*)\"");
                    if (tm.Success) name = WebUtility.HtmlDecode(tm.Groups[1].Value).Trim();
                }
                if (name.Length > 0 && (names[pkg].Length == 0 || names[pkg] == pkg))
                {
                    names[pkg] = name;
                }
                if (order.Count >= 60) break;
            }

            List<SearchHit> list = new List<SearchHit>();
            for (int i = 0; i < order.Count && list.Count < 25; i++)
            {
                string pkg = order[i];
                string name = names[pkg];
                if (name.Length == 0) name = pkg;
                list.Add(new SearchHit { Name = name, Package = pkg });
            }
            return list;
        }

        private static List<SearchHit> SearchWandoujia(string query)
        {
            string url = "https://www.wandoujia.com/search?key=" + Uri.EscapeDataString(query);
            string html = HttpGet(url);

            List<SearchHit> list = new List<SearchHit>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Regex tag = new Regex("<a\\b[^>]*>", RegexOptions.IgnoreCase);
            foreach (Match m in tag.Matches(html))
            {
                string t = m.Value;
                Match nm = Regex.Match(t, "data-app-name=\"([^\"]*)\"");
                Match pm = Regex.Match(t, "data-app-pname=\"([A-Za-z0-9_.]+)\"");
                if (!nm.Success || !pm.Success) continue;
                string pkg = pm.Groups[1].Value;
                string name = WebUtility.HtmlDecode(nm.Groups[1].Value).Trim();
                if (name.Length == 0 || !seen.Add(pkg)) continue;
                list.Add(new SearchHit { Name = name, Package = pkg });
                if (list.Count >= 25) break;
            }
            return list;
        }

        private static List<SearchHit> SearchAptoide(string query)
        {
            string url = "https://ws75.aptoide.com/api/7/apps/search/query=" +
                         Uri.EscapeDataString(query) + "/limit=25";
            string json = HttpGet(url);

            List<SearchHit> list = new List<SearchHit>();
            Regex rx = new Regex(
                "\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*,\\s*\"package\"\\s*:\\s*\"([A-Za-z0-9_.]+)\"");
            foreach (Match m in rx.Matches(json))
            {
                string name = m.Groups[1].Value;
                try { name = Regex.Unescape(name); } catch { }
                name = WebUtility.HtmlDecode(name).Trim();
                string pkg = m.Groups[2].Value;
                if (name.Length == 0) name = pkg;
                list.Add(new SearchHit { Name = name, Package = pkg });
                if (list.Count >= 25) break;
            }
            return list;
        }

        private static string HttpGet(string url)
        {
            using (HttpResponseMessage resp = Client.GetAsync(url).Result)
            {
                resp.EnsureSuccessStatusCode();
                return resp.Content.ReadAsStringAsync().Result;
            }
        }
    }

    internal static class ApkVersions
    {
        public static VersionFetchResult Fetch(string apkeepPath, string package, string source)
        {
            VersionFetchResult result = new VersionFetchResult();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(
                    apkeepPath, "-l -a \"" + package + "\" -d " + source);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.Start();
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(25000))
                    {
                        try { p.Kill(); } catch { }
                        result.Error = "Timed out while fetching versions.";
                        return result;
                    }
                    p.WaitForExit();

                    string all = stdout + "\n" + stderr;
                    ParseVersions(all, result);

                    if (p.ExitCode != 0)
                    {
                        string msg = (stderr + " " + stdout).Trim();
                        if (msg.Length > 240) msg = msg.Substring(0, 240);
                        result.Error = msg.Length == 0 ? ("apkeep exited with code " + p.ExitCode) : msg;
                        result.Versions.Clear();
                    }
                    else if (result.Versions.Count == 0)
                    {
                        result.Error = "No versions available on this source.";
                    }
                }
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        private static void ParseVersions(string all, VersionFetchResult result)
        {
            int idx = all.IndexOf("Versions available", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return;
            string body = all.Substring(idx);
            int nl = body.IndexOf('\n');
            if (nl >= 0) body = body.Substring(nl + 1);

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] parts = body.Split(new char[] { ',', '\n', '\r', '|' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string v = parts[i].Trim();
                if (v.Length == 0 || v.Length > 40) continue;
                if (!Regex.IsMatch(v, "^[0-9][0-9A-Za-z._-]*$")) continue;
                if (v.IndexOf("apk", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (seen.Add(v)) result.Versions.Add(v);
            }
            result.Versions.Reverse();
        }
    }

    internal sealed class YybInfo
    {
        public string Package = "";
        public string Name = "";
        public string Version = "";
        public string Md5 = "";
        public long Size;
        public string Url = "";
        public string Error = "";
        public bool NotFound;

        public bool Ok { get { return Error.Length == 0 && Url.Length > 0; } }
    }

    internal static class YybSource
    {
        private static readonly HttpClient Client =
            Shared.CreateHttpClient(TimeSpan.FromSeconds(25));

        public static YybInfo Fetch(string package)
        {
            YybInfo info = new YybInfo();
            info.Package = package ?? "";
            if (info.Package.Length == 0)
            {
                info.Error = "Empty package name.";
                return info;
            }

            try
            {
                string url = "https://sj.qq.com/appdetail/" + Uri.EscapeDataString(info.Package);
                string html;
                using (HttpResponseMessage resp = Client.GetAsync(url).Result)
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        info.Error = "应用宝未收录该应用。";
                        return info;
                    }
                    resp.EnsureSuccessStatusCode();
                    html = resp.Content.ReadAsStringAsync().Result;
                }

                Parse(html, info);

                if (info.Md5.Length == 0 && info.Error.Length == 0)
                {
                    info.NotFound = true;
                    info.Error = "应用宝未收录该应用。";
                }
                else if (info.Error.Length == 0)
                {
                    info.Url = "https://imtt.dd.qq.com/16891/apk/" + info.Md5 + ".apk";
                }
            }
            catch { }
            return info;
        }

        private static void Parse(string html, YybInfo info)
        {
            int card = html.IndexOf("\"cardId\":\"yybn_game_basic_info\"", StringComparison.Ordinal);
            int items = card < 0 ? -1 : html.IndexOf("\"itemData\":", card, StringComparison.Ordinal);
            if (items < 0) return;

            int segLen = Math.Min(60000, html.Length - items);
            string seg = html.Substring(items, segLen);

            Match mp = Regex.Match(seg, "\"pkg_name\":\"([^\"]+)\"");
            if (!mp.Success) return;
            string found = mp.Groups[1].Value;
            if (!string.Equals(found, info.Package, StringComparison.OrdinalIgnoreCase))
            {
                info.NotFound = true;
                info.Error = "应用宝未收录该应用。";
                return;
            }

            int end = seg.IndexOf("\"pkg_name\":", mp.Index + 10, StringComparison.Ordinal);
            string obj = end > mp.Index ? seg.Substring(mp.Index, end - mp.Index) : seg.Substring(mp.Index);

            Match m = Regex.Match(obj, "\"name\":\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (m.Success) info.Name = Shared.Unescape(m.Groups[1].Value);
            m = Regex.Match(obj, "\"md_5\":\"([0-9A-Fa-f]{32})\"");
            if (m.Success) info.Md5 = m.Groups[1].Value.ToUpperInvariant();
            m = Regex.Match(obj, "\"version_name\":\"([^\"]+)\"");
            if (m.Success) info.Version = m.Groups[1].Value.Trim();
            m = Regex.Match(obj, "\"apk_size\":\"(\\d+)\"");
            if (m.Success)
            {
                long size;
                if (long.TryParse(m.Groups[1].Value, out size)) info.Size = size;
            }
            m = Regex.Match(obj, "\"download_url\":\"([^\"]+)\"");
            if (m.Success && m.Groups[1].Value.Length > 0)
            {
                info.Url = Shared.Unescape(m.Groups[1].Value);
            }
            if (info.Md5.Length == 0 && info.Url.Length == 0)
                info.Error = "应用宝暂未提供该应用的安装包。";
            if (info.Name.Length == 0) info.Name = info.Package;
        }
    }

    internal sealed class AptoideInfo
    {
        public bool Ok;
        public string Package = "";
        public string Name = "";
        public string Version = "";
        public string Url = "";
        public long Size;
    }

    internal static class AptoideSource
    {
        private static readonly HttpClient Client =
            Shared.CreateHttpClient(TimeSpan.FromSeconds(15));

        public static AptoideInfo Fetch(string package)
        {
            AptoideInfo info = new AptoideInfo();
            info.Package = package ?? "";
            if (info.Package.Length == 0)
            {
                return info;
            }
            try
            {
                string url = "https://ws75.aptoide.com/api/7/app/get/package_name=" +
                             Uri.EscapeDataString(info.Package);
                using (HttpResponseMessage resp = Client.GetAsync(url).Result)
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        return info;
                    }
                    string json = resp.Content.ReadAsStringAsync().Result;
                    if (json.IndexOf("\"status\":\"OK\"", StringComparison.Ordinal) < 0)
                    {
                        return info;
                    }

                    int data = json.IndexOf("\"data\":{", StringComparison.Ordinal);
                    int file = data < 0 ? -1 : json.IndexOf("\"file\":{", data, StringComparison.Ordinal);
                    if (data < 0 || file < 0)
                    {
                        return info;
                    }

                    string head = json.Substring(data, file - data);
                    Match m = Regex.Match(head,
                        "\"name\":\"((?:[^\"\\\\]|\\\\.)*)\",\"package\":\"" +
                        Regex.Escape(info.Package) + "\"");
                    if (m.Success) info.Name = Shared.Unescape(m.Groups[1].Value);

                    string fseg = json.Substring(file, Math.Min(5000, json.Length - file));
                    Match mv = Regex.Match(fseg, "\"vername\":\"([^\"]*)\"");
                    if (mv.Success) info.Version = mv.Groups[1].Value.Trim();
                    Match mp = Regex.Match(fseg, "\"path\":\"([^\"]+)\"");
                    if (mp.Success) info.Url = Shared.Unescape(mp.Groups[1].Value);
                    Match ms = Regex.Match(fseg, "\"filesize\":(\\d+)");
                    if (ms.Success) long.TryParse(ms.Groups[1].Value, out info.Size);
                    if (info.Name.Length == 0) info.Name = info.Package;
                    if (info.Url.Length == 0) return info;
                    info.Ok = true;
                }
            }
            catch { }
            return info;
        }
    }

    internal sealed class WandoujiaInfo
    {
        public bool Ok;
        public bool NotFound;
        public string Package = "";
        public string Name = "";
        public string Version = "";
        public string Url = "";
        public long Size;
        public string Error = "";
    }

    /// <summary>豌豆荚（国内源）：详情页拿包名/版本，下载 dot 跳转到 25pp CDN 的 APK 直链。</summary>
    internal static class WandoujiaSource
    {
        private static readonly HttpClient Client =
            Shared.CreateHttpClient(TimeSpan.FromSeconds(25));

        public static WandoujiaInfo Fetch(string package)
        {
            WandoujiaInfo info = new WandoujiaInfo();
            info.Package = package ?? "";
            if (info.Package.Length == 0)
            {
                info.Error = "Empty package name.";
                return info;
            }

            string html;
            try
            {
                string pageUrl = "https://www.wandoujia.com/apps/" + Uri.EscapeDataString(info.Package);
                using (HttpResponseMessage resp = Client.GetAsync(pageUrl).Result)
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        info.NotFound = true;
                        info.Error = "豌豆荚未收录该应用。";
                        return info;
                    }
                    if (!resp.IsSuccessStatusCode)
                    {
                        info.Error = "豌豆荚返回 " + (int)resp.StatusCode + "。";
                        return info;
                    }
                    html = resp.Content.ReadAsStringAsync().Result;
                }
            }
            catch (Exception ex)
            {
                info.Error = Shared.Shorten(Shared.Unwrap(ex).Message, 90);
                return info;
            }

            Match id = Regex.Match(html,
                "data-app-id=\"(\\d+)\"[^>]*data-app-pname=\"([^\"]+)\"");
            if (!id.Success ||
                !string.Equals(WebUtility.HtmlDecode(id.Groups[2].Value), info.Package,
                               StringComparison.OrdinalIgnoreCase))
            {
                info.NotFound = true;
                info.Error = "豌豆荚未收录该应用。";
                return info;
            }

            Match name = Regex.Match(html, "data-app-name=\"([^\"]*)\"");
            if (name.Success) info.Name = WebUtility.HtmlDecode(name.Groups[1].Value).Trim();
            Match ver = Regex.Match(html, "data-app-vname=\"([^\"]*)\"");
            if (ver.Success) info.Version = WebUtility.HtmlDecode(ver.Groups[1].Value).Trim();
            if (info.Name.Length == 0) info.Name = info.Package;

            string appId = id.Groups[1].Value;
            string dl = "https://www.wandoujia.com/apps/" + appId +
                        "/download/dot?ch=detail_qr_dl&pos=detail-ndownload-" +
                        Uri.EscapeDataString(info.Package);

            try
            {
                // 只要响应头，拿到跳转后的 CDN 地址和体积，不在这里读整个安装包
                using (HttpResponseMessage resp =
                    Client.GetAsync(dl, HttpCompletionOption.ResponseHeadersRead).Result)
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        info.Error = "豌豆荚下载跳转失败（" + (int)resp.StatusCode + "）。";
                        return info;
                    }
                    string finalUrl = resp.RequestMessage.RequestUri.ToString();
                    if (finalUrl.IndexOf(".apk", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        info.Error = "豌豆荚没有返回 APK 直链。";
                        return info;
                    }
                    info.Url = finalUrl;
                    long len = resp.Content.Headers.ContentLength ?? 0;
                    if (len > 0) info.Size = len;
                }
            }
            catch (Exception ex)
            {
                info.Error = Shared.Shorten(Shared.Unwrap(ex).Message, 90);
                return info;
            }

            info.Ok = info.Url.Length > 0;
            return info;
        }
    }

    internal sealed class FdroidInfo
    {
        public bool Ok;
        public bool NotFound;
        public string Package = "";
        public string Name = "";
        public string Version = "";
        public string Url = "";
        public long Size;
        public string Error = "";
    }

    /// <summary>F-Droid 开源仓库，优先走清华 TUNA 国内镜像，官方站作为后备。</summary>
    internal static class FdroidSource
    {
        private const string MirrorRepo = "https://mirrors.tuna.tsinghua.edu.cn/fdroid/repo/";
        private const string OfficialRepo = "https://f-droid.org/repo/";

        private static readonly HttpClient Client =
            Shared.CreateHttpClient(TimeSpan.FromSeconds(20));
        // 清华镜像会拦截带 Chrome UA 的请求，探测和下载都改用无 UA 的客户端
        private static readonly HttpClient FileClient = CreateFileClient();

        private static HttpClient CreateFileClient()
        {
            HttpClientHandler handler = new HttpClientHandler();
            try
            {
                handler.AutomaticDecompression =
                    DecompressionMethods.GZip | DecompressionMethods.Deflate;
            }
            catch { }
            HttpClient client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(20);
            return client;
        }

        public static FdroidInfo Fetch(string package)
        {
            FdroidInfo info = new FdroidInfo();
            info.Package = package ?? "";
            if (info.Package.Length == 0)
            {
                info.Error = "Empty package name.";
                return info;
            }

            string json;
            try
            {
                string api = "https://f-droid.org/api/v1/packages/" +
                             Uri.EscapeDataString(info.Package);
                using (HttpResponseMessage resp = Client.GetAsync(api).Result)
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        info.NotFound = true;
                        info.Error = "F-Droid 未收录该应用。";
                        return info;
                    }
                    if (!resp.IsSuccessStatusCode)
                    {
                        info.Error = "F-Droid 返回 " + (int)resp.StatusCode + "。";
                        return info;
                    }
                    json = resp.Content.ReadAsStringAsync().Result;
                }
            }
            catch (Exception ex)
            {
                info.Error = Shared.Shorten(Shared.Unwrap(ex).Message, 90);
                return info;
            }

            Match suggested = Regex.Match(json, "\"suggestedVersionCode\":(\\d+)");
            if (!suggested.Success)
            {
                info.NotFound = true;
                info.Error = "F-Droid 没有该应用的版本信息。";
                return info;
            }

            string versionName = "";
            string versionCode = suggested.Groups[1].Value;
            MatchCollection versions = Regex.Matches(json,
                "\"versionName\":\"([^\"]*)\",\"versionCode\":(\\d+)");
            for (int i = 0; i < versions.Count; i++)
            {
                if (versions[i].Groups[2].Value != versionCode) continue;
                versionName = versions[i].Groups[1].Value.Trim();
                break;
            }
            if (versionName.Length == 0 && versions.Count > 0)
                versionName = versions[0].Groups[1].Value.Trim();

            string fileName = info.Package + "_" + versionCode + ".apk";
            string[] repos = new string[] { MirrorRepo, OfficialRepo };
            for (int i = 0; i < repos.Length; i++)
            {
                long size;
                string finalUrl;
                if (!Probe(repos[i] + fileName, out size, out finalUrl)) continue;
                info.Url = finalUrl;
                info.Size = size;
                info.Version = versionName;
                info.Name = info.Package;
                info.Ok = true;
                return info;
            }

            info.Error = "F-Droid 镜像与官方站都没有可用的 APK。";
            return info;
        }

        private static bool Probe(string url, out long size, out string finalUrl)
        {
            size = 0;
            finalUrl = "";
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Head, url))
                using (HttpResponseMessage resp =
                    FileClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).Result)
                {
                    if (!resp.IsSuccessStatusCode) return false;
                    finalUrl = resp.RequestMessage.RequestUri.ToString();
                    long len = resp.Content.Headers.ContentLength ?? 0;
                    if (len > 0) size = len;
                    return finalUrl.IndexOf(".apk", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }
    }

    internal sealed class CustomSource
    {
        public string Name = "";
        public string Template = "";

        public override string ToString()
        {
            return Name + "    " + Template;
        }
    }

    internal sealed class CustomSourceInfo
    {
        public bool Ok;
        public string Name = "";
        public string Version = "";
        public string Url = "";
        public long Size;
        public string Error = "";
    }

    /// <summary>用户自建的直链源，存放在注册表里，每行「名称|URL 模板」。</summary>
    internal static class CustomSources
    {
        internal const string ConfigName = "custom_sources.txt";
        internal const int MaxCount = 10;

        private static readonly HttpClient Client =
            Shared.CreateHttpClient(TimeSpan.FromSeconds(20));

        public static List<CustomSource> Load()
        {
            List<CustomSource> list = new List<CustomSource>();
            string raw = MainForm.ReadConfig(ConfigName);
            if (raw.Length == 0) return list;
            string[] lines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length && list.Count < MaxCount; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                int cut = line.IndexOf('|');
                if (cut <= 0 || cut >= line.Length - 1) continue;
                CustomSource cs = new CustomSource();
                cs.Name = line.Substring(0, cut).Trim();
                cs.Template = line.Substring(cut + 1).Trim();
                if (cs.Name.Length == 0 || cs.Template.Length == 0) continue;
                list.Add(cs);
            }
            return list;
        }

        public static void Save(List<CustomSource> list)
        {
            List<string> lines = new List<string>();
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    string n = (list[i].Name ?? "").Replace("|", " ")
                                .Replace("\r", " ").Replace("\n", " ").Trim();
                    string t = (list[i].Template ?? "").Replace("|", "%7C")
                                .Replace("\r", "").Replace("\n", "").Trim();
                    if (n.Length == 0 || t.Length == 0) continue;
                    lines.Add(n + "|" + t);
                }
            }
            if (lines.Count == 0) MainForm.DeleteConfig(ConfigName);
            else MainForm.WriteConfig(ConfigName, string.Join("\n", lines.ToArray()));
        }

        public static int IndexOf(List<CustomSource> list, string name)
        {
            if (list == null || string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        public static string BuildUrl(CustomSource source, string package, string version)
        {
            if (source == null) return "";
            string t = source.Template ?? "";
            if (t.Length == 0) return "";
            string enc = Uri.EscapeDataString(package ?? "");
            string ver = Uri.EscapeDataString(version ?? "");
            return t.Replace("{pkg}", enc).Replace("{package}", enc)
                    .Replace("{ver}", ver).Replace("{version}", ver).Trim();
        }

        public static CustomSourceInfo Fetch(CustomSource source, string package, string version)
        {
            CustomSourceInfo info = new CustomSourceInfo();
            info.Name = source == null ? "" : source.Name;
            string url = BuildUrl(source, package, version);
            if (url.Length == 0)
            {
                info.Error = "模板为空";
                return info;
            }
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                info.Error = "模板缺少 http(s):// 前缀";
                return info;
            }

            try
            {
                using (HttpResponseMessage resp = Client.GetAsync(
                    url, HttpCompletionOption.ResponseHeadersRead).Result)
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        info.Error = "HTTP " + (int)resp.StatusCode;
                        return info;
                    }

                    string finalUrl = url;
                    try
                    {
                        if (resp.RequestMessage != null && resp.RequestMessage.RequestUri != null)
                            finalUrl = resp.RequestMessage.RequestUri.ToString();
                    }
                    catch { }

                    string media = "";
                    try
                    {
                        if (resp.Content.Headers.ContentType != null &&
                            resp.Content.Headers.ContentType.MediaType != null)
                            media = resp.Content.Headers.ContentType.MediaType;
                    }
                    catch { }

                    long len = -1;
                    try
                    {
                        if (resp.Content.Headers.ContentLength.HasValue)
                            len = resp.Content.Headers.ContentLength.Value;
                    }
                    catch { }

                    string lower = media.ToLowerInvariant();
                    bool binary = lower.IndexOf("android", StringComparison.Ordinal) >= 0 ||
                                  lower.IndexOf("octet-stream", StringComparison.Ordinal) >= 0;
                    string tail = finalUrl.ToLowerInvariant();
                    int qmark = tail.IndexOf('?');
                    if (qmark >= 0) tail = tail.Substring(0, qmark);
                    bool apkUrl = tail.EndsWith(".apk", StringComparison.Ordinal);

                    if (apkUrl || binary)
                    {
                        info.Ok = true;
                        info.Url = finalUrl;
                        if (len > 0) info.Size = len;
                        return info;
                    }

                    string body = resp.Content.ReadAsStringAsync().Result ?? "";
                    ParseBody(body, finalUrl, info);
                }
            }
            catch (Exception ex)
            {
                info.Error = Shared.Shorten(ex.Message, 90);
            }
            return info;
        }

        private static void ParseBody(string body, string baseUrl, CustomSourceInfo info)
        {
            if (body.Length == 0)
            {
                info.Error = "响应为空";
                return;
            }

            string hit = FirstMatch(body, new string[]
            {
                "\"download_url\"", "\"downloadUrl\"", "\"url\"", "\"apk\"", "\"path\"", "\"link\""
            });
            if (hit.Length == 0)
            {
                Match href = Regex.Match(body, "href=\"([^\"]+\\.apk[^\"]*)\"", RegexOptions.IgnoreCase);
                if (href.Success) hit = href.Groups[1].Value;
            }
            if (hit.Length == 0)
            {
                info.Error = "响应里没有可用的下载地址";
                return;
            }

            hit = Shared.Unescape(hit.Trim());
            if (!hit.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !hit.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try { hit = new Uri(new Uri(baseUrl), hit).ToString(); }
                catch { }
            }

            Match mv = Regex.Match(body, "\"version(?:_name|Name)?\"\\s*:\\s*\"([^\"]+)\"");
            if (mv.Success) info.Version = mv.Groups[1].Value.Trim();
            Match ms = Regex.Match(body, "\"(?:size|fileSize|filesize|apk_size)\"\\s*:\\s*\"?(\\d+)");
            if (ms.Success) long.TryParse(ms.Groups[1].Value, out info.Size);

            info.Url = hit;
            info.Ok = true;
        }

        private static string FirstMatch(string body, string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                Match m = Regex.Match(body, Regex.Escape(keys[i]) + "\\s*:\\s*\"([^\"]+)\"");
                if (m.Success)
                {
                    string v = m.Groups[1].Value.Trim();
                    if (v.Length > 0) return v;
                }
            }
            return "";
        }
    }

    internal static class DirectDownload
    {
        private static readonly HttpClient Client =
            Shared.CreateHttpClient(TimeSpan.FromMinutes(60));
        private static readonly HttpClient PlainClient = CreatePlainClient();

        private static HttpClient CreatePlainClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromMinutes(60);
            return client;
        }

        private static HttpClient ClientFor(string url)
        {
            // 清华 F-Droid 镜像对 Chrome UA 返回 403，走无 UA 客户端
            if (url != null &&
                url.IndexOf("mirrors.tuna.tsinghua.edu.cn", StringComparison.OrdinalIgnoreCase) >= 0)
                return PlainClient;
            return Client;
        }

        public static void ToFileEx(string url, string target, long expectedSize,
            Action<long, long> progress, System.Threading.CancellationToken token)
        {
            string tmp = target + ".part";
            try
            {
                using (HttpResponseMessage resp = ClientFor(url).GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).Result)
                {
                    resp.EnsureSuccessStatusCode();
                    long total = expectedSize;
                    long? len = resp.Content.Headers.ContentLength;
                    if (len.HasValue && len.Value > 0) total = len.Value;

                    using (Stream input = resp.Content.ReadAsStreamAsync().Result)
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[131072];
                        long done = 0;
                        DateTime lastReport = DateTime.MinValue;
                        while (true)
                        {
                            token.ThrowIfCancellationRequested();
                            int n = input.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            fs.Write(buf, 0, n);
                            done += n;
                            if (progress != null)
                            {
                                DateTime now = DateTime.UtcNow;
                                if ((now - lastReport).TotalMilliseconds >= 200)
                                {
                                    lastReport = now;
                                    progress(done, total);
                                }
                            }
                        }
                        if (progress != null) progress(done, total);
                    }
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(tmp, target);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }

    internal sealed class AdbDevice
    {
        public string Serial = "";
        public string Model = "";
        public string State = "";

        public override string ToString()
        {
            return string.IsNullOrEmpty(Model) || Model == Serial
                ? Serial
                : Model + "   ·   " + Serial;
        }
    }

    internal static class AdbTool
    {
        public static readonly int[] AllPorts = new int[]
        {
            7555, 16384, 5555, 5556, 62001, 62025, 21503, 58526
        };

        public static string FindAdb()
        {
            try
            {
                string builtin = Program.EnsureBuiltinAdb();
                if (!string.IsNullOrEmpty(builtin)) return builtin;
            }
            catch { }

            List<string> candidates = new List<string>();

            string pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        string f = Path.Combine(dirs[i].Trim(), "adb.exe");
                        if (File.Exists(f)) return f;
                    }
                    catch { }
                }
            }

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            AddCandidate(candidates, local, "Android\\Sdk\\platform-tools\\adb.exe");
            AddCandidate(candidates, local, "MuMuPlayer-12.0\\shell\\adb.exe");
            AddCandidate(candidates, local, "Genymobile\\Genymotion\\tools\\adb.exe");
            AddCandidate(candidates, local, "Genymobile\\Genymotion\\adb.exe");
            AddCandidate(candidates, user, "AppData\\Local\\Android\\Sdk\\platform-tools\\adb.exe");
            AddCandidate(candidates, user, "AppData\\Local\\Genymobile\\Genymotion\\tools\\adb.exe");

            string androidHome = Environment.GetEnvironmentVariable("ANDROID_HOME");
            string androidSdkRoot = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
            if (!string.IsNullOrEmpty(androidHome))
                AddCandidate(candidates, androidHome, "platform-tools\\adb.exe");
            if (!string.IsNullOrEmpty(androidSdkRoot))
                AddCandidate(candidates, androidSdkRoot, "platform-tools\\adb.exe");

            string[] bases = new string[] {
                pf, pf86,
                "C:\\", "D:\\",
                "C:\\Program Files", "D:\\Program Files",
                "C:\\Program Files (x86)", "D:\\Program Files (x86)"
            };
            string[] rels = new string[] {
                "Netease\\MuMuPlayer-12.0\\shell\\adb.exe",
                "Netease\\MuMuPlayer-12.0\\vmonitor\\bin\\adb_server.exe",
                "Genymobile\\Genymotion\\tools\\adb.exe",
                "Genymobile\\Genymotion\\adb.exe",
                "LDPlayer\\LDPlayer9\\adb.exe",
                "LDPlayer\\LDPlayer4\\adb.exe",
                "BlueStacks_nxt\\HD-Adb.exe",
                "BlueStacks\\HD-Adb.exe",
                "Nox\\bin\\adb.exe",
                "Microvirt\\MEmu\\adb.exe",
                "platform-tools\\adb.exe",
                "Android\\platform-tools\\adb.exe",
                "adb.exe"
            };
            for (int i = 0; i < bases.Length; i++)
            {
                if (string.IsNullOrEmpty(bases[i])) continue;
                for (int j = 0; j < rels.Length; j++)
                    AddCandidate(candidates, bases[i], rels[j]);
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < candidates.Count; i++)
            {
                string c = candidates[i];
                if (!seen.Add(c)) continue;
                try { if (File.Exists(c)) return c; } catch { }
            }
            return null;
        }

        private static void AddCandidate(List<string> list, string root, string rel)
        {
            try
            {
                if (!string.IsNullOrEmpty(root)) list.Add(Path.Combine(root, rel));
            }
            catch { }
        }

        public static List<AdbDevice> Devices(string adb)
        {
            List<AdbDevice> list = new List<AdbDevice>();
            string output = Run(adb, "devices -l", 8000);
            string[] lines = output.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("List of devices")) continue;
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                string state = parts[1];
                if (state != "device" && state != "offline" && state != "unauthorized") continue;
                AdbDevice d = new AdbDevice();
                d.Serial = parts[0];
                d.State = state;
                for (int p = 2; p < parts.Length; p++)
                {
                    if (parts[p].StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                        d.Model = parts[p].Substring(6).Replace('_', ' ');
                }
                if (string.IsNullOrEmpty(d.Model)) d.Model = d.Serial;
                list.Add(d);
            }
            return list;
        }

        public static void ConnectPorts(string adb, int[] ports)
        {
            if (ports == null) return;
            for (int i = 0; i < ports.Length; i++)
                Run(adb, "connect 127.0.0.1:" + ports[i], 2500);
        }

        public static void ConnectEmulators(string adb)
        {
            ConnectPorts(adb, AllPorts);
            Run(adb, "connect 192.168.56.101:5555", 2000);
        }

        public static string Push(string adb, string serial, string apkPath, string remotePath)
        {
            string output = Run(adb,
                "-s " + Quote(serial) + " push " + Quote(apkPath) + " " + Quote(remotePath),
                120000);
            if (output.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("cannot", StringComparison.OrdinalIgnoreCase) >= 0)
                return string.IsNullOrEmpty(output) ? "adb push failed." : output;
            return "";
        }

        public static bool PackageExists(string adb, string serial, string package)
        {
            if (string.IsNullOrEmpty(package)) return false;
            string output = Run(adb,
                "-s " + Quote(serial) + " shell pm path " + Quote(package), 6000);
            return output.IndexOf("package:", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string OpenApkWith(string adb, string serial, string remotePath, string package)
        {
            string output = Run(adb,
                "-s " + Quote(serial) + " shell am start -a android.intent.action.VIEW" +
                " -d " + Quote("file://" + remotePath) +
                " -t " + Quote("application/vnd.android.package-archive") +
                " -p " + Quote(package) +
                " --grant-read-uri-permission", 15000);
            if (output.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Run(adb,
                    "-s " + Quote(serial) + " shell monkey -p " + Quote(package) +
                    " -c android.intent.category.LAUNCHER 1", 15000);
            }
            return output;
        }

        public static bool MatchesProfile(string id, AdbDevice device)
        {
            if (device == null) return false;
            string serial = device.Serial ?? "";
            string model = (device.Model ?? "").ToLowerInvariant();
            bool studio = serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) ||
                          model.Contains("sdk gphone") || model.Contains("gphone") ||
                          model.Contains("emulator");
            if (id == "adb-studio") return studio;
            if (studio) return false;
            return MatchesProfile(id, serial);
        }

        public static bool MatchesProfile(string id, string serial)
        {
            if (string.IsNullOrEmpty(id) || id == "adb-auto") return true;
            serial = serial ?? "";
            if (id == "adb-phone")
                return !serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) &&
                       !serial.StartsWith("127.0.0.1:", StringComparison.OrdinalIgnoreCase) &&
                       !serial.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase);
            if (id == "adb-studio")
                return serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase);
            if (id == "adb-wsa") return serial.IndexOf(":58526", StringComparison.OrdinalIgnoreCase) >= 0;
            if (id == "adb-yyb") return serial.IndexOf(":5555", StringComparison.OrdinalIgnoreCase) >= 0;
            if (id == "adb-mumu")
                return serial.IndexOf(":7555", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.IndexOf(":16384", StringComparison.OrdinalIgnoreCase) >= 0;
            if (id == "adb-nox")
                return serial.IndexOf(":62001", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.IndexOf(":62025", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.IndexOf(":21503", StringComparison.OrdinalIgnoreCase) >= 0;
            if (id == "adb-genymotion")
                return serial.IndexOf("192.168.56.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.IndexOf(":5555", StringComparison.OrdinalIgnoreCase) >= 0;
            if (id == "adb-ld" || id == "adb-bluestacks")
                return serial.IndexOf(":5555", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.IndexOf(":5556", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.IndexOf(":58526", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        public static string RemoteApkPath(string package, string apkPath)
        {
            string name = Path.GetFileNameWithoutExtension(apkPath);
            if (string.IsNullOrEmpty(name)) name = package;
            if (string.IsNullOrEmpty(name)) name = "app";
            StringBuilder safe = new StringBuilder();
            for (int i = 0; i < name.Length && safe.Length < 56; i++)
            {
                char c = name[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                    (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.')
                    safe.Append(c);
                else
                    safe.Append('_');
            }
            if (safe.Length == 0) safe.Append("app");
            string ext = Shared.PackageExt(apkPath);
            if (ext.Length == 0) ext = ".apk";
            return "/sdcard/Download/" + safe + ext;
        }

        public static string Install(string adb, string serial, string apkPath)
        {
            string output = Run(adb,
                "-s " + Quote(serial) + " install -r -d " + Quote(apkPath), 180000);
            if (output.IndexOf("Success", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            if (output.IndexOf("TIMEOUT", StringComparison.OrdinalIgnoreCase) >= 0)
                return "adb install timed out.";
            return string.IsNullOrEmpty(output) ? "adb install failed." : output;
        }

        public static string InstallPackage(string adb, string serial, string packagePath, string package)
        {
            string ext = Shared.PackageExt(packagePath);
            if (ext == ".apk") return Install(adb, serial, packagePath);
            if (ext.Length == 0)
                return "Unsupported package type: " + Path.GetExtension(packagePath).ToLowerInvariant();

            string temp = Path.Combine(Path.GetTempPath(),
                "ApkPredatorInstall_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                if (string.IsNullOrEmpty(package))
                {
                    try
                    {
                        using (ZipArchive zip = ZipFile.OpenRead(packagePath))
                        {
                            ZipArchiveEntry manifest = zip.GetEntry("manifest.json");
                            if (manifest != null)
                            {
                                using (StreamReader reader = new StreamReader(manifest.Open()))
                                {
                                    Match m = Regex.Match(reader.ReadToEnd(),
                                        "\"package_name\"\\s*:\\s*\"([^\"]+)\"");
                                    if (m.Success) package = m.Groups[1].Value;
                                }
                            }
                        }
                    }
                    catch { }
                }

                List<string> apkFiles = new List<string>();
                List<string> obbFiles = new List<string>();
                using (ZipArchive zip = ZipFile.OpenRead(packagePath))
                {
                    int index = 0;
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (entry.Length == 0) continue;
                        string entryName = entry.FullName.Replace('\\', '/');
                        string file = Path.GetFileName(entryName);
                        if (file.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                        {
                            string target = Path.Combine(temp, index + "_" + file);
                            entry.ExtractToFile(target, true);
                            apkFiles.Add(target);
                            index++;
                        }
                        else if (ext == ".xapk" &&
                                 file.EndsWith(".obb", StringComparison.OrdinalIgnoreCase))
                        {
                            int marker = entryName.IndexOf("Android/obb/", StringComparison.OrdinalIgnoreCase);
                            string rel;
                            if (marker >= 0)
                            {
                                rel = entryName.Substring(marker);
                            }
                            else
                            {
                                int obb = entryName.IndexOf("obb/", StringComparison.OrdinalIgnoreCase);
                                if (obb < 0) continue;
                                rel = "Android/" + entryName.Substring(obb);
                            }
                            string[] parts = rel.Split('/');
                            bool unsafePath = false;
                            for (int i = 0; i < parts.Length; i++)
                            {
                                if (parts[i] == ".." || parts[i].IndexOf(':') >= 0 ||
                                    parts[i].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                                {
                                    unsafePath = true;
                                    break;
                                }
                            }
                            if (unsafePath) throw new InvalidDataException("XAPK contains an unsafe OBB path.");
                            string target = Path.Combine(temp, rel.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            entry.ExtractToFile(target, true);
                            obbFiles.Add(rel);
                        }
                    }
                }

                if (apkFiles.Count == 0) return "No APK files were found inside the package.";
                string baseName = (package ?? "").ToLowerInvariant() + ".apk";
                apkFiles.Sort(delegate(string a, string b)
                {
                    string an = Path.GetFileName(a).ToLowerInvariant();
                    string bn = Path.GetFileName(b).ToLowerInvariant();
                    bool ab = an == "base.apk" || an.EndsWith("_base.apk", StringComparison.Ordinal) ||
                              an.EndsWith("_" + baseName, StringComparison.Ordinal);
                    bool bb = bn == "base.apk" || bn.EndsWith("_base.apk", StringComparison.Ordinal) ||
                              bn.EndsWith("_" + baseName, StringComparison.Ordinal);
                    if (ab != bb) return ab ? -1 : 1;
                    return string.Compare(an, bn, StringComparison.Ordinal);
                });

                StringBuilder args = new StringBuilder();
                args.Append("-s ").Append(Quote(serial)).Append(" install-multiple -r -d");
                for (int i = 0; i < apkFiles.Count; i++)
                    args.Append(' ').Append(Quote(apkFiles[i]));
                string output = Run(adb, args.ToString(), 300000);
                if (output.IndexOf("Success", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    if (output.IndexOf("TIMEOUT", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "adb install-multiple timed out.";
                    return string.IsNullOrEmpty(output) ? "adb install-multiple failed." : output;
                }

                for (int i = 0; i < obbFiles.Count; i++)
                {
                    string local = Path.Combine(temp, obbFiles[i].Replace('/', Path.DirectorySeparatorChar));
                    string remote = "/sdcard/" + obbFiles[i];
                    string remoteDir = Path.GetDirectoryName(remote).Replace('\\', '/');
                    Run(adb, "-s " + Quote(serial) + " shell mkdir -p " + Quote(remoteDir), 10000);
                    string pushError = Push(adb, serial, local, remote);
                    if (!string.IsNullOrEmpty(pushError)) return pushError;
                }
                return "";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        public static string Version(string adb)
        {
            if (string.IsNullOrEmpty(adb)) return "adb was not found.";
            return Run(adb, "version", 5000);
        }

        public static string Launch(string adb, string serial, string package)
        {
            if (string.IsNullOrEmpty(package)) return "";
            return Run(adb,
                "-s " + Quote(serial) + " shell monkey -p " + Quote(package) +
                " -c android.intent.category.LAUNCHER 1", 15000);
        }

        private static string Quote(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
        }

        private static string Run(string adb, string args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(adb, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                try { psi.WorkingDirectory = Path.GetDirectoryName(adb); } catch { }

                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.Start();
                    Task<string> stdout = p.StandardOutput.ReadToEndAsync();
                    Task<string> stderr = p.StandardError.ReadToEndAsync();
                    bool exited = p.WaitForExit(timeoutMs);
                    if (!exited)
                    {
                        try { p.Kill(); } catch { }
                    }
                    string output = "";
                    try { output = stdout.Result + stderr.Result; } catch { }
                    if (!exited) output += Environment.NewLine + "TIMEOUT";
                    return output.Trim();
                }
            }
            catch (Exception ex)
            {
                return "ERROR: " + ex.Message;
            }
        }
    }

    internal static class MyAppTool
    {
        public static bool IsInstalled()
        {
            if (IsRunning()) return true;
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] roots = new string[]
            {
                Path.Combine(pf, "Tencent\\Androws\\Application"),
                Path.Combine(pf86, "Tencent\\Androws\\Application"),
                Path.Combine(local, "Tencent\\Androws\\Application"),
                "D:\\Program Files\\Tencent\\Androws\\Application",
                "D:\\Program Files (x86)\\Tencent\\Androws\\Application"
            };
            for (int i = 0; i < roots.Length; i++)
            {
                try
                {
                    if (!Directory.Exists(roots[i])) continue;
                    if (File.Exists(Path.Combine(roots[i], "adb.exe"))) return true;
                    string[] versions = Directory.GetDirectories(roots[i]);
                    for (int j = 0; j < versions.Length; j++)
                    {
                        if (File.Exists(Path.Combine(versions[j], "adb.exe")) ||
                            File.Exists(Path.Combine(versions[j], "应用宝.exe")) ||
                            File.Exists(Path.Combine(versions[j], "PCYYB.exe")))
                            return true;
                    }
                }
                catch { }
            }

            string[] uninstallRoots = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            for (int i = 0; i < uninstallRoots.Length; i++)
            {
                try
                {
                    using (RegistryKey root = Registry.LocalMachine.OpenSubKey(uninstallRoots[i], false))
                    {
                        if (root == null) continue;
                        string[] names = root.GetSubKeyNames();
                        for (int j = 0; j < names.Length; j++)
                        {
                            using (RegistryKey app = root.OpenSubKey(names[j], false))
                            {
                                if (app == null) continue;
                                string display = Convert.ToString(app.GetValue("DisplayName"));
                                if (display.IndexOf("应用宝", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    display.IndexOf("PCYYB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    display.IndexOf("Androws", StringComparison.OrdinalIgnoreCase) >= 0)
                                    return true;
                            }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        public static string FindLauncher()
        {
            string[] keys = new string[]
            {
                @"HKEY_LOCAL_MACHINE\Software\Classes\Androws.apk\shell\open\command",
                @"HKEY_CURRENT_USER\Software\Classes\Androws.apk\shell\open\command",
                @"HKEY_CLASSES_ROOT\Androws.apk\shell\open\command"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                try
                {
                    object v = Registry.GetValue(keys[i], "", null);
                    if (v == null) continue;
                    string cmd = Convert.ToString(v).Trim();
                    string exe = cmd;
                    if (exe.StartsWith("\"", StringComparison.Ordinal))
                    {
                        int end = exe.IndexOf('"', 1);
                        if (end > 1) exe = exe.Substring(1, end - 1);
                    }
                    else
                    {
                        int sp = exe.IndexOf(' ');
                        if (sp > 0) exe = exe.Substring(0, sp);
                    }
                    exe = exe.Trim();
                    if (File.Exists(exe)) return exe;
                }
                catch { }
            }

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] candidates = new string[]
            {
                Path.Combine(pf, "Tencent\\Androws\\Application\\AndrowsLauncher.exe"),
                Path.Combine(pf86, "Tencent\\Androws\\Application\\AndrowsLauncher.exe"),
                "D:\\Program Files\\Tencent\\Androws\\Application\\AndrowsLauncher.exe",
                "D:\\Program Files (x86)\\Tencent\\Androws\\Application\\AndrowsLauncher.exe",
                "E:\\Program Files\\Tencent\\Androws\\Application\\AndrowsLauncher.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                try { if (File.Exists(candidates[i])) return candidates[i]; }
                catch { }
            }
            return null;
        }

        public static bool IsRunning()
        {            try
            {
                Process[] processes = Process.GetProcesses();
                for (int i = 0; i < processes.Length; i++)
                {
                    Process p = processes[i];
                    try
                    {
                        string name = p.ProcessName;
                        if (name.IndexOf("应用宝", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("PCYYB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Androws", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                        string path = p.MainModule.FileName;
                        if (path.IndexOf("\\Tencent\\Androws\\", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }
            return false;
        }
    }

    internal static class ApkStartTool
    {
        public static string FindExecutable()
        {
            try
            {
                string bundled = Path.Combine(Application.StartupPath,
                    "runtimes", "ApkStart", "app", "ApkStart.exe");
                if (File.Exists(bundled)) return bundled;
                // exe 放在子目录（如 dist）时，运行时可能在上层目录
                string parent = Path.GetDirectoryName(Application.StartupPath.TrimEnd('\\'));
                if (!string.IsNullOrEmpty(parent))
                {
                    string sibling = Path.Combine(parent,
                        "runtimes", "ApkStart", "app", "ApkStart.exe");
                    if (File.Exists(sibling)) return sibling;
                }
                string legacy = Path.Combine(Application.StartupPath,
                    "ApkStart", "app", "ApkStart.exe");
                if (File.Exists(legacy)) return legacy;
            }
            catch { }

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] roots = new string[]
            {
                Path.Combine(local, "Programs\\ApkStart"),
                Path.Combine(local, "ApkStart"),
                Path.Combine(local, "Microsoft\\WindowsApps"),
                Path.Combine(pf, "ApkStart"),
                Path.Combine(pf86, "ApkStart"),
                "D:\\Program Files\\ApkStart",
                "D:\\Apps\\ApkStart"
            };
            string[] names = new string[] { "ApkStart.exe", "apkstart.exe" };
            for (int i = 0; i < roots.Length; i++)
            {
                for (int j = 0; j < names.Length; j++)
                {
                    try
                    {
                        string f = Path.Combine(roots[i], names[j]);
                        if (File.Exists(f)) return f;
                    }
                    catch { }
                }
            }

            try
            {
                string repo = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
                using (RegistryKey packages = Registry.CurrentUser.OpenSubKey(repo, false))
                {
                    if (packages != null)
                    {
                        string[] packageNames = packages.GetSubKeyNames();
                        for (int i = 0; i < packageNames.Length; i++)
                        {
                            if (!packageNames[i].StartsWith("RoutineMiku.ApkStart_", StringComparison.OrdinalIgnoreCase))
                                continue;
                            using (RegistryKey pkg = packages.OpenSubKey(packageNames[i], false))
                            {
                                if (pkg == null) continue;
                                string folder = Convert.ToString(pkg.GetValue("PackageRootFolder"));
                                if (string.IsNullOrEmpty(folder)) continue;
                                string f = Path.Combine(folder, "app", "ApkStart.exe");
                                if (File.Exists(f)) return f;
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                string windowsApps = Path.Combine(pf, "WindowsApps");
                string[] packageDirs = Directory.GetDirectories(windowsApps, "RoutineMiku.ApkStart_*");
                for (int i = 0; i < packageDirs.Length; i++)
                {
                    string f = Path.Combine(packageDirs[i], "app", "ApkStart.exe");
                    if (File.Exists(f)) return f;
                }
            }
            catch { }

            string[] appPathKeys = new string[]
            {
                @"Software\Microsoft\Windows\CurrentVersion\App Paths\ApkStart.exe",
                @"Software\Microsoft\Windows\CurrentVersion\App Paths\apkstart.exe"
            };
            for (int i = 0; i < appPathKeys.Length; i++)
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(appPathKeys[i], false))
                    {
                        if (k != null)
                        {
                            string v = Convert.ToString(k.GetValue(""));
                            if (!string.IsNullOrEmpty(v) && File.Exists(v)) return v;
                        }
                    }
                }
                catch { }
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(appPathKeys[i], false))
                    {
                        if (k != null)
                        {
                            string v = Convert.ToString(k.GetValue(""));
                            if (!string.IsNullOrEmpty(v) && File.Exists(v)) return v;
                        }
                    }
                }
                catch { }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    for (int j = 0; j < names.Length; j++)
                    {
                        try
                        {
                            string f = Path.Combine(dirs[i].Trim(), names[j]);
                            if (File.Exists(f)) return f;
                        }
                        catch { }
                    }
                }
            }
            return null;
        }

        public static string Open(string apk)
        {
            try
            {
                string exe = FindExecutable();
                if (string.IsNullOrEmpty(exe))
                {
                    if (HasApkStartAssociation()) return OpenViaShell(apk);
                    return "ApkStart was not found.";
                }

                ProcessStartInfo psi = new ProcessStartInfo(exe, "\"" + apk + "\"");
                psi.UseShellExecute = true;
                try { psi.WorkingDirectory = Path.GetDirectoryName(exe); } catch { }
                Process.Start(psi);
                return "";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public const string StoreId = "9ND6SVJQFX5H";

        public static string FindWinget()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string direct = Path.Combine(local, "Microsoft\\WindowsApps\\winget.exe");
            try { if (File.Exists(direct)) return direct; } catch { }

            string pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        string f = Path.Combine(dirs[i].Trim(), "winget.exe");
                        if (File.Exists(f)) return f;
                    }
                    catch { }
                }
            }
            return null;
        }

        public static string Install(out string output)
        {
            output = "";
            string winget = FindWinget();
            if (string.IsNullOrEmpty(winget)) return "winget was not found.";

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(winget,
                    "install --id " + StoreId + " --source msstore" +
                    " --accept-package-agreements --accept-source-agreements");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.Start();
                    Task<string> stdout = p.StandardOutput.ReadToEndAsync();
                    Task<string> stderr = p.StandardError.ReadToEndAsync();
                    bool exited = p.WaitForExit(900000);
                    if (!exited)
                    {
                        try { p.Kill(); } catch { }
                        return "ApkStart installation timed out.";
                    }
                    try { output = (stdout.Result + stderr.Result).Trim(); }
                    catch { }
                    if (p.ExitCode != 0)
                        return string.IsNullOrEmpty(output)
                            ? "winget install failed."
                            : output;
                }

                for (int i = 0; i < 30; i++)
                {
                    if (FindExecutable() != null) return "";
                    System.Threading.Thread.Sleep(1000);
                }
                return "";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static string OpenStore()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(
                    "ms-windows-store://pdp/?ProductId=" + StoreId);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return "";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static bool HasApkStartAssociation()
        {
            try
            {
                string progId = "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.apk\UserChoice", false))
                {
                    if (k != null) progId = Convert.ToString(k.GetValue("ProgId")).Trim();
                }
                if (string.IsNullOrEmpty(progId))
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.apk", false))
                    {
                        if (k != null) progId = Convert.ToString(k.GetValue("")).Trim();
                    }
                }
                if (string.IsNullOrEmpty(progId)) return false;

                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(
                    progId + @"\shell\open\command", false))
                {
                    if (k == null) return false;
                    string command = Convert.ToString(k.GetValue(""));
                    return command.IndexOf("apkstart", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static string OpenViaShell(string apk)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(apk);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return "";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }

    internal enum InstallerKind
    {
        Adb,
        ApkStart,
        DragDrop,
        DeviceApp
    }

    internal sealed class InstallerOption
    {
        public string Id = "";
        public string GroupZh = "";
        public string GroupEn = "";
        public string NameZh = "";
        public string NameEn = "";
        public string DescZh = "";
        public string DescEn = "";
        public string Url = "";
        public InstallerKind Kind = InstallerKind.Adb;
        public int[] Ports;
        public string[] Packages;
    }

    internal static class InstallerCatalog
    {
        public static List<InstallerOption> All()
        {
            List<InstallerOption> list = new List<InstallerOption>();

            Add(list, "adb-auto", "通用", "GENERAL",
                "内置 ADB（推荐）", "Built-in ADB (recommended)",
                "已打包 platform-tools，无需另装 adb；自动识别设备",
                "Bundled platform-tools; no separate adb install; auto-detect devices",
                InstallerKind.Adb, AdbTool.AllPorts, null,
                "https://developer.android.com/tools/releases/platform-tools");

            Add(list, "apkstart", "电脑端", "DESKTOP",
                "ApkStart（Windows 直装）", "ApkStart (Windows)",
                "Windows 原生运行 APK；未安装时可由软件一键安装",
                "Run APKs natively; install it from this app if missing",
                InstallerKind.ApkStart, null, null,
                "https://apps.microsoft.com/detail/9nd6svjqfx5h");

            Add(list, "dragdrop", "电脑端", "DESKTOP",
                "拖拽到模拟器", "Drag to emulator",
                "打开 APK 所在位置，拖入已启动的模拟器窗口",
                "Open the APK folder and drag it into an emulator window",
                InstallerKind.DragDrop, null, null, "");

            Add(list, "adb-studio", "模拟器", "EMULATORS",
                "Android Studio 模拟器", "Android Studio emulator",
                "官方模拟器，ADB 安装；需先启动 AVD",
                "Official emulator via ADB; start an AVD first",
                InstallerKind.Adb, new int[] { 5555 }, null,
                "https://developer.android.com/studio");

            Add(list, "adb-yyb", "模拟器", "EMULATORS",
                "应用宝电脑版", "Tencent MyApp PC",
                "腾讯应用宝；ADB 5555，未开启 ADB 时自动改用应用宝本机安装",
                "Tencent MyApp on ADB 5555; falls back to its local installer when ADB is off",
                InstallerKind.Adb, new int[] { 5555 }, null,
                "https://sj.qq.com/download");

            Add(list, "adb-genymotion", "模拟器", "EMULATORS",
                "Genymotion", "Genymotion",
                "专业安卓虚拟机，ADB 安装；需先启动设备",
                "Professional Android VM via ADB; start a device first",
                InstallerKind.Adb, new int[] { 5555 }, null,
                "https://www.genymotion.com/download/");

            Add(list, "adb-wsa", "模拟器", "EMULATORS",
                "WSA 安卓子系统", "WSA Android subsystem",
                "Win11 子系统，连接 58526；官方已停止支持",
                "Windows 11 subsystem on port 58526; officially discontinued",
                InstallerKind.Adb, new int[] { 58526 }, null,
                "https://learn.microsoft.com/windows/android/wsa/");

            Add(list, "adb-mumu", "模拟器", "EMULATORS",
                "MuMu 模拟器", "MuMu Player",
                "网易 MuMu，自动连接 7555 / 16384",
                "NetEase MuMu, connect 7555 / 16384",
                InstallerKind.Adb, new int[] { 7555, 16384 }, null,
                "https://mumu.163.com/");

            Add(list, "adb-ld", "模拟器", "EMULATORS",
                "雷电模拟器", "LDPlayer",
                "LDPlayer，自动连接 5555 / 5556",
                "LDPlayer, connect 5555 / 5556",
                InstallerKind.Adb, new int[] { 5555, 5556 }, null,
                "https://www.ldplayer.net/");

            Add(list, "adb-bluestacks", "模拟器", "EMULATORS",
                "BlueStacks 模拟器", "BlueStacks",
                "蓝叠，自动连接 5555 / 58526",
                "BlueStacks, connect 5555 / 58526",
                InstallerKind.Adb, new int[] { 5555, 58526 }, null,
                "https://www.bluestacks.com/");

            Add(list, "adb-nox", "模拟器", "EMULATORS",
                "夜神模拟器", "Nox Player",
                "夜神，自动连接 62001 / 62025",
                "Nox, connect 62001 / 62025",
                InstallerKind.Adb, new int[] { 62001, 62025, 21503 }, null,
                "https://www.bignox.com/");

            Add(list, "adb-phone", "手机端", "ON DEVICE",
                "USB 手机（ADB）", "USB phone (ADB)",
                "连接已开启 USB 调试的手机，不扫描模拟器端口",
                "Connect a USB-debugging phone; do not scan emulator ports",
                InstallerKind.Adb, new int[0], null,
                "https://developer.android.com/tools/releases/platform-tools");

            Add(list, "sai", "手机端", "ON DEVICE",
                "SAI（分包安装）", "SAI (split APK)",
                "手机端分包安装器；APK 推送到手机后打开",
                "On-device split installer; push APK then open SAI",
                InstallerKind.DeviceApp, null, new string[] { "com.aefyr.sai" },
                "https://github.com/Aefyr/SAI");

            Add(list, "installerx", "手机端", "ON DEVICE",
                "InstallerX", "InstallerX",
                "手机端安装器；支持 Shizuku / root",
                "On-device installer; supports Shizuku / root",
                InstallerKind.DeviceApp, null,
                new string[] { "com.rosan.installer.x.revived", "com.rosan.installer.x" },
                "https://github.com/wxxsfxyzm/InstallerX-Revived");

            Add(list, "universal", "手机端", "ON DEVICE",
                "Universal Installer", "Universal Installer",
                "手机端分包安装器；支持 Shizuku",
                "On-device split installer; supports Shizuku",
                InstallerKind.DeviceApp, null, new string[] { "app.pwhs.universalinstaller" },
                "https://github.com/pass-with-high-score/universal-installer");

            Add(list, "mt", "手机端", "ON DEVICE",
                "MT 管理器", "MT Manager",
                "手机端文件管理器；推送后在手机中选择安装",
                "On-device file manager; push then install from the phone",
                InstallerKind.DeviceApp, null, new string[] { "bin.mt.plus" },
                "https://mt2.cn/");

            Add(list, "xapk", "手机端", "ON DEVICE",
                "XAPK Installer", "XAPK Installer",
                "手机端 XAPK/APK 安装器；推送后打开",
                "On-device XAPK/APK installer; push then open",
                InstallerKind.DeviceApp, null, new string[] { "com.wuliang.xapkinstaller" },
                "https://apkpure.com/xapk-installer-android/com.wuliang.xapkinstaller");

            return list;
        }

        private static void Add(
            List<InstallerOption> list, string id,
            string groupZh, string groupEn,
            string nameZh, string nameEn,
            string descZh, string descEn,
            InstallerKind kind, int[] ports, string[] packages, string url)
        {
            InstallerOption o = new InstallerOption();
            o.Id = id;
            o.GroupZh = groupZh;
            o.GroupEn = groupEn;
            o.NameZh = nameZh;
            o.NameEn = nameEn;
            o.DescZh = descZh;
            o.DescEn = descEn;
            o.Kind = kind;
            o.Ports = ports;
            o.Packages = packages;
            o.Url = url;
            list.Add(o);
        }
    }

    internal sealed class EmulatorSource
    {
        public string Url = "";
        public string LabelZh = "";
        public string LabelEn = "";

        public EmulatorSource(string url, string labelZh, string labelEn)
        {
            Url = url;
            LabelZh = labelZh;
            LabelEn = labelEn;
        }
    }

    internal sealed class EmulatorPackage
    {
        public string Id = "";
        public string NameZh = "";
        public string NameEn = "";
        public string DescZh = "";
        public string DescEn = "";
        public string Url = "";
        public string SizeZh = "";
        public string SizeEn = "";
        public string FileName = "";
        public List<EmulatorSource> Sources = new List<EmulatorSource>();
    }

    internal static class EmulatorCatalog
    {
        public static List<EmulatorPackage> All()
        {
            List<EmulatorPackage> list = new List<EmulatorPackage>();

            Add(list, "mumu", "MuMu 模拟器", "MuMu Player",
                "网易 MuMu，在线安装器，下载后自动拉取完整引擎",
                "NetEase MuMu online installer; fetches the full engine",
                "https://mumu.nie.netease.com/api/dl/win?channel=gw-win",
                "在线安装器 · 约 6 MB", "Online installer · ~6 MB", "MuMuSetup.exe");

            Add(list, "ldplayer", "雷电模拟器 9", "LDPlayer 9",
                "雷电安卓 9 内核，在线安装器，ADB 5555 / 5556",
                "LDPlayer Android 9 online installer; ADB 5555 / 5556",
                "https://lddl01.ldmnq.com/downloader/ldplayerinst9.exe",
                "在线安装器 · 约 2 MB", "Online installer · ~2 MB", "LDPlayerSetup.exe");

            EmulatorPackage bs = Add(list, "bluestacks", "BlueStacks 5", "BlueStacks 5",
                "蓝叠 5，国内完整包优先，ADB 5555 / 58526",
                "BlueStacks 5, China package first; ADB 5555 / 58526",
                "https://cloud.bluestacks.com/api/getdownloadnow?platform=win&bluestacks_version=bs5&preferred_lang=zh-CN",
                "国内包 · 约 13 MB", "China package · ~13 MB", "BlueStacksSetup.exe");
            bs.Sources.Insert(0, new EmulatorSource(
                "http://bst-appcenter.oss-cn-beijing.aliyuncs.com/package/BluestacksCnSetup.exe",
                "蓝叠中国站", "BlueStacks China"));

            EmulatorPackage nox = Add(list, "nox", "夜神模拟器", "Nox Player",
                "夜神完整安装包，国内站优先，体积较大，ADB 62001 / 62025",
                "Nox full installer, China site first; large download; ADB 62001 / 62025",
                "https://www.bignox.com/en/download/fullPackage?formal",
                "完整包 · 约 600 MB", "Full package · ~600 MB", "NoxSetup.exe");
            nox.Sources.Insert(0, new EmulatorSource(
                "https://www.yeshen.com/cn/download/fullPackage?formal",
                "夜神中国站", "Nox China"));

            return list;
        }

        private static EmulatorPackage Add(List<EmulatorPackage> list, string id,
            string nameZh, string nameEn, string descZh, string descEn,
            string url, string sizeZh, string sizeEn, string fileName)
        {
            EmulatorPackage p = new EmulatorPackage();
            p.Id = id;
            p.NameZh = nameZh;
            p.NameEn = nameEn;
            p.DescZh = descZh;
            p.DescEn = descEn;
            p.Url = url;
            p.SizeZh = sizeZh;
            p.SizeEn = sizeEn;
            p.FileName = fileName;
            p.Sources.Add(new EmulatorSource(url, "官方站", "Official"));
            list.Add(p);
            return p;
        }

        public static string CacheDir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, "ApkPredatorGui", "emulators");
        }
    }

    internal sealed class EmulatorDownloadDialog : Form
    {
        private readonly bool zh;
        private readonly List<EmulatorPackage> packs;
        private readonly bool[] picked;
        private readonly string[] status;
        private BufferedListBox list;
        private NeonButton startBtn;
        private NeonButton closeBtn;
        private NeonButton selectBtn;
        private GradientBar fill;
        private Label percent;
        private Panel track;
        private System.Threading.CancellationTokenSource cts;
        private bool running;

        public EmulatorDownloadDialog(bool zh)
        {
            this.zh = zh;
            packs = EmulatorCatalog.All();
            picked = new bool[packs.Count];
            status = new string[packs.Count];
            Build();
        }

        private string L(string a, string b)
        {
            return zh ? a : b;
        }

        private void Build()
        {
            Text = L("下载模拟器", "Download emulators");
            ClientSize = new Size(600, 492);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            DoubleBuffered = true;
            KeyPreview = true;

            Label title = new Label();
            title.Text = L("模拟器下载中心", "Emulator downloads");
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.Font = Theme.Ui(17f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 18);

            Label sub = new Label();
            sub.Text = L("勾选需要的模拟器，国内源优先，失败自动切官方站",
                         "Tick the emulators you need; China sources are tried first, official sites as fallback");
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.Transparent;
            sub.Font = Theme.Ui(9f, FontStyle.Regular);
            sub.AutoSize = true;
            sub.Location = new Point(26, 50);

            list = new BufferedListBox();
            list.Location = new Point(24, 82);
            list.Size = new Size(552, 244);
            list.BackColor = Theme.Surface;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = Theme.Ui(9.75f, FontStyle.Regular);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 60;
            list.IntegralHeight = false;
            list.DrawItem += DrawItem;
            list.MouseDown += delegate(object s, MouseEventArgs e)
            {
                int i = list.IndexFromPoint(e.Location);
                if (i < 0 || i >= packs.Count || running) return;
                picked[i] = !picked[i];
                list.SelectedIndex = i;
                list.Invalidate();
                UpdateButtons();
            };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (running) return;
                if (e.KeyCode == Keys.Space && list.SelectedIndex >= 0)
                {
                    e.SuppressKeyPress = true;
                    picked[list.SelectedIndex] = !picked[list.SelectedIndex];
                    list.Invalidate();
                    UpdateButtons();
                }
            };
            for (int i = 0; i < packs.Count; i++) list.Items.Add(packs[i]);
            if (list.Items.Count > 0) list.SelectedIndex = 0;

            track = new Panel();
            track.Location = new Point(24, 342);
            track.Size = new Size(552, 8);
            track.BackColor = Theme.Alpha(26);

            fill = new GradientBar();
            fill.Location = new Point(0, 0);
            fill.Size = new Size(0, 8);
            fill.Radius = 4;
            track.Controls.Add(fill);

            percent = new Label();
            percent.Text = "0%";
            percent.ForeColor = Theme.Muted;
            percent.BackColor = Color.Transparent;
            percent.Font = Theme.Ui(8.5f, FontStyle.Regular);
            percent.AutoSize = true;
            percent.Location = new Point(534, 326);

            Label note = new Label();
            note.Text = L("安装包保存在本机缓存目录，安装完成后可直接在安装器目录中选择",
                          "Installers are cached locally; pick the emulator in the installer catalog afterwards");
            note.ForeColor = Theme.Alpha(140);
            note.BackColor = Color.Transparent;
            note.Font = Theme.Ui(8.5f, FontStyle.Regular);
            note.AutoSize = true;
            note.Location = new Point(26, 360);

            selectBtn = new NeonButton();
            selectBtn.Kind = BtnKind.Ghost;
            selectBtn.Text = L("全选", "Select all");
            selectBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            selectBtn.Size = new Size(96, 34);
            selectBtn.BackColor = Color.Transparent;
            selectBtn.Location = new Point(24, 438);
            selectBtn.Click += delegate
            {
                if (running) return;
                bool anyOff = false;
                for (int i = 0; i < picked.Length; i++) if (!picked[i]) anyOff = true;
                for (int i = 0; i < picked.Length; i++) picked[i] = anyOff;
                selectBtn.Text = anyOff ? L("清空", "Clear") : L("全选", "Select all");
                list.Invalidate();
                UpdateButtons();
            };

            closeBtn = new NeonButton();
            closeBtn.Kind = BtnKind.Secondary;
            closeBtn.Text = L("关闭", "Close");
            closeBtn.Font = Theme.Ui(9.5f, FontStyle.Regular);
            closeBtn.Size = new Size(96, 34);
            closeBtn.BackColor = Color.Transparent;
            closeBtn.Location = new Point(376, 438);
            closeBtn.Click += delegate
            {
                if (running && cts != null) cts.Cancel();
                Close();
            };

            startBtn = new NeonButton();
            startBtn.Kind = BtnKind.Primary;
            startBtn.Text = L("下载并安装", "Download & install");
            startBtn.Font = Theme.Ui(9.5f, FontStyle.Bold);
            startBtn.Size = new Size(136, 34);
            startBtn.BackColor = Color.Transparent;
            startBtn.Location = new Point(478, 438);
            startBtn.Click += delegate { StartDownloads(); };

            Controls.Add(title);
            Controls.Add(sub);
            Controls.Add(list);
            Controls.Add(track);
            Controls.Add(percent);
            Controls.Add(note);
            Controls.Add(selectBtn);
            Controls.Add(closeBtn);
            Controls.Add(startBtn);
            UpdateButtons();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogChrome.Apply(this, list);
        }

        private void UpdateButtons()
        {
            bool any = false;
            for (int i = 0; i < picked.Length; i++) if (picked[i]) any = true;
            startBtn.Enabled = any && !running;
        }

        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= packs.Count) return;
            EmulatorPackage p = packs[e.Index];
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush back = new SolidBrush(sel ? Theme.Alpha(30) : Theme.Surface))
                e.Graphics.FillRectangle(back, e.Bounds);

            int x = e.Bounds.X + 16;
            int y = e.Bounds.Y + (e.Bounds.Height - 16) / 2 - 6;
            Rectangle box = new Rectangle(x, y, 16, 16);
            using (Pen pen = new Pen(Theme.Alpha(picked[e.Index] ? 230 : 80), 1f))
                e.Graphics.DrawRectangle(pen, box);
            if (picked[e.Index])
            {
                using (SolidBrush b = new SolidBrush(Theme.AccentA))
                    e.Graphics.FillRectangle(b, box);
                using (Pen pen = new Pen(Theme.PrimaryText, 2f))
                {
                    e.Graphics.DrawLine(pen, box.X + 4, box.Y + 8, box.X + 7, box.Y + 11);
                    e.Graphics.DrawLine(pen, box.X + 7, box.Y + 11, box.X + 12, box.Y + 5);
                }
            }

            TextRenderer.DrawText(e.Graphics, zh ? p.NameZh : p.NameEn, Theme.Ui(10f, FontStyle.Bold),
                new Rectangle(x + 30, e.Bounds.Y + 8, 300, 20), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            string right = status[e.Index];
            if (string.IsNullOrEmpty(right)) right = zh ? p.SizeZh : p.SizeEn;
            TextRenderer.DrawText(e.Graphics, right, Theme.Ui(8.5f, FontStyle.Regular),
                new Rectangle(e.Bounds.Right - 210, e.Bounds.Y + 8, 196, 20), Theme.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, zh ? p.DescZh : p.DescEn, Theme.Ui(8.5f, FontStyle.Regular),
                new Rectangle(x + 30, e.Bounds.Y + 32, e.Bounds.Width - 60, 18), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        private void StartDownloads()
        {
            if (running) return;
            List<int> selected = new List<int>();
            for (int i = 0; i < picked.Length; i++) if (picked[i]) selected.Add(i);
            if (selected.Count == 0) return;

            running = true;
            cts = new System.Threading.CancellationTokenSource();
            startBtn.Enabled = false;
            selectBtn.Enabled = false;
            closeBtn.Text = L("取消", "Cancel");
            Ui(delegate { fill.Width = 0; percent.Text = "0%"; });

            System.Threading.CancellationToken token = cts.Token;
            Task.Factory.StartNew(delegate
            {
                List<int> downloaded = new List<int>();
                List<string> files = new List<string>();

                // 先把勾选的安装包全部下完，再逐个启动安装器，避免多个安装器同时弹窗
                for (int n = 0; n < selected.Count; n++)
                {
                    int idx = selected[n];
                    if (token.IsCancellationRequested) break;
                    EmulatorPackage p = packs[idx];
                    Ui(delegate
                    {
                        fill.Width = 0;
                        percent.Text = "0%";
                        status[idx] = L("准备下载…", "Preparing…");
                        list.Invalidate();
                    });

                    try
                    {
                        string dir = EmulatorCatalog.CacheDir();
                        Directory.CreateDirectory(dir);
                        string target = Path.Combine(dir, p.FileName);
                        string usedLabel = "";
                        string usedLabelEn = "";
                        Exception lastError = null;
                        bool saved = false;

                        // 同一个安装包按源顺序试：国内 CDN 在前，官方站兜底
                        for (int s = 0; s < p.Sources.Count; s++)
                        {
                            if (token.IsCancellationRequested) break;
                            EmulatorSource src = p.Sources[s];
                            if (p.Sources.Count > 1)
                            {
                                int sourceNo = s + 1;
                                int sourceCount = p.Sources.Count;
                                string labelZh = src.LabelZh;
                                string labelEn = src.LabelEn;
                                Ui(delegate
                                {
                                    fill.Width = 0;
                                    percent.Text = "0%";
                                    status[idx] = L("换源 " + sourceNo + "/" + sourceCount + "：" + labelZh,
                                                    "Source " + sourceNo + "/" + sourceCount + ": " + labelEn);
                                    list.Invalidate();
                                });
                            }

                            try
                            {
                                DirectDownload.ToFileEx(src.Url, target, 0, delegate(long done, long size)
                                {
                                    int pct = size > 0 ? (int)(done * 100 / size) : 0;
                                    if (pct > 100) pct = 100;
                                    Ui(delegate
                                    {
                                        fill.Width = (int)(552L * pct / 100);
                                        percent.Text = pct + "%";
                                        status[idx] = (zh ? "下载中 " : "Downloading ") + pct + "%";
                                        list.Invalidate();
                                    });
                                }, token);

                                long len = 0;
                                try { len = new FileInfo(target).Length; } catch { }
                                if (len < 1048576L || !IsPeFile(target))
                                    throw new InvalidDataException(L("下载内容不是有效的安装程序",
                                                                     "Downloaded file is not a valid installer"));
                                usedLabel = src.LabelZh;
                                usedLabelEn = src.LabelEn;
                                saved = true;
                                break;
                            }
                            catch (System.OperationCanceledException)
                            {
                                throw;
                            }
                            catch (Exception ex)
                            {
                                lastError = ex;
                                try { if (File.Exists(target)) File.Delete(target); } catch { }
                            }
                        }

                        if (!saved)
                            throw lastError ?? new InvalidDataException(
                                L("所有下载源都没有返回有效安装包", "No source returned a valid installer"));

                        downloaded.Add(idx);
                        files.Add(target);
                        Ui(delegate
                        {
                            fill.Width = 552;
                            percent.Text = "100%";
                            status[idx] = L("已下载（" + usedLabel + "）", "Downloaded (" + usedLabelEn + ")");
                            list.Invalidate();
                        });
                    }
                    catch (System.OperationCanceledException)
                    {
                        Ui(delegate { status[idx] = L("已取消", "Canceled"); list.Invalidate(); });
                        break;
                    }
                    catch (Exception ex)
                    {
                        Exception real = Shared.Unwrap(ex);
                        Ui(delegate
                        {
                            status[idx] = L("失败：", "Failed: ") + Shared.Shorten(real.Message, 40);
                            list.Invalidate();
                        });
                    }
                }

                for (int n = 0; n < downloaded.Count; n++)
                {
                    if (token.IsCancellationRequested) break;
                    int idx = downloaded[n];
                    string target = files[n];
                    Ui(delegate
                    {
                        status[idx] = L("安装程序运行中…", "Installer running…");
                        list.Invalidate();
                    });
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(target);
                        psi.UseShellExecute = true;
                        Process proc = Process.Start(psi);
                        if (proc != null)
                        {
                            try { proc.WaitForExit(1800000); } catch { }
                        }
                        Ui(delegate
                        {
                            status[idx] = L("安装程序已关闭", "Installer closed");
                            list.Invalidate();
                        });
                    }
                    catch
                    {
                        Ui(delegate
                        {
                            status[idx] = L("已下载，启动安装失败", "Downloaded, install launch failed");
                            list.Invalidate();
                        });
                    }
                }

                Ui(delegate
                {
                    running = false;
                    startBtn.Enabled = true;
                    selectBtn.Enabled = true;
                    closeBtn.Text = L("关闭", "Close");
                    UpdateButtons();
                });
            }, token);
        }

        private static bool IsPeFile(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    int a = fs.ReadByte();
                    int b = fs.ReadByte();
                    return a == 'M' && b == 'Z';
                }
            }
            catch { return false; }
        }

        private void Ui(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (cts != null) cts.Cancel();
            base.OnFormClosing(e);
        }
    }

    internal static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDPIAware();

        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll")]
        internal static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern bool ReleaseCapture();

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        internal static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);
    }

    internal static class Theme
    {
        public static bool Light { get; private set; }
        public static Color Bg;
        public static Color Text;
        public static Color Muted;
        public static Color AccentA;
        public static Color AccentB;
        public static Color Green;
        public static Color Red;
        public static Color Amber;
        public static Color Surface;
        public static Color SurfaceAlt;
        public static Color LogText;
        public static Color Placeholder;

        static Theme()
        {
            Apply(false);
        }

        public static void Apply(bool light)
        {
            Light = light;
            if (light)
            {
                Bg = Color.FromArgb(255, 255, 255);
                Text = Color.FromArgb(18, 19, 20);
                Muted = Color.FromArgb(96, 101, 106);
                AccentA = Color.FromArgb(0, 0, 0);
                AccentB = Color.FromArgb(60, 60, 60);
                Green = Color.FromArgb(0, 0, 0);
                Red = Color.FromArgb(90, 90, 90);
                Amber = Color.FromArgb(80, 80, 80);
                Surface = Color.FromArgb(249, 250, 251);
                SurfaceAlt = Color.FromArgb(242, 244, 246);
                LogText = Color.FromArgb(35, 36, 38);
                Placeholder = Color.FromArgb(148, 151, 154);
            }
            else
            {
                Bg = Color.FromArgb(0, 0, 0);
                Text = Color.FromArgb(245, 246, 247);
                Muted = Color.FromArgb(184, 189, 195);
                AccentA = Color.FromArgb(255, 255, 255);
                AccentB = Color.FromArgb(205, 205, 205);
                Green = Color.FromArgb(255, 255, 255);
                Red = Color.FromArgb(128, 128, 128);
                Amber = Color.FromArgb(200, 200, 200);
                Surface = Color.FromArgb(4, 5, 6);
                SurfaceAlt = Color.FromArgb(10, 11, 12);
                LogText = Color.FromArgb(224, 226, 228);
                Placeholder = Color.FromArgb(92, 94, 96);
            }
        }

        public static Color Alpha(int alpha)
        {
            return Light
                ? Color.FromArgb(alpha, 0, 0, 0)
                : Color.FromArgb(alpha, 255, 255, 255);
        }

        public static Color PrimaryText
        {
            get { return Light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(10, 10, 10); }
        }

        public static Font Ui(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style);
        }
    }

    internal static class DrawUtil
    {
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d < 2) d = 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

    }

    internal static class GlassBackdrop
    {
        public static void Paint(Graphics g, Rectangle r)
        {
            g.Clear(Theme.Bg);
        }
    }

    internal class GlassPanel : Panel
    {
        public GlassPanel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }
    }

    internal class GlassTable : TableLayoutPanel
    {
        public GlassTable()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }
    }

    internal sealed class GradientBar : Control
    {
        public Color TopColor = Theme.AccentA;
        public Color BottomColor = Theme.AccentB;
        public int Radius = 3;

        public GradientBar()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = DrawUtil.Round(r, Radius))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                TopColor, BottomColor, 90f))
            {
                g.FillPath(b, p);
            }
        }
    }

    internal sealed class RoundedPanel : Panel
    {
        public int Radius = 6;
        public Color FillColor = Theme.Surface;
        public Color StrokeColor = Theme.Alpha(46);

        public RoundedPanel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = DrawUtil.Round(r, Radius))
            {
                using (SolidBrush b = new SolidBrush(FillColor))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(StrokeColor, 1f))
                    g.DrawPath(pen, p);
            }
            using (Pen hl = new Pen(Theme.Alpha(30)))
            {
                g.DrawLine(hl, Radius + 4, 1,
                    Math.Max(Radius + 4, Width - Radius - 4), 1);
            }
        }
    }

    internal sealed class LogoMark : Control
    {
        public int Radius = 12;

        public LogoMark()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(46, 46);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = DrawUtil.Round(r, Radius))
            {
                Color logoTop = Theme.Light ? Color.FromArgb(255, 255, 255)
                                            : Color.FromArgb(20, 20, 20);
                Color logoBottom = Theme.Light ? Color.FromArgb(235, 237, 239)
                                               : Color.FromArgb(0, 0, 0);
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    logoTop, logoBottom, 90f))
                {
                    g.FillPath(bg, p);
                }
                GraphicsState st = g.Save();
                g.SetClip(p);
                using (LinearGradientBrush gloss = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(8, Height / 2)),
                    Theme.Alpha(50), Theme.Alpha(0), 90f))
                {
                    g.FillRectangle(gloss, 0, 0, Width, Height / 2);
                }
                g.Restore(st);
                Color borderLight = Theme.Light ? Color.FromArgb(0, 0, 0)
                                                : Color.FromArgb(255, 255, 255);
                Color borderDark = Theme.Light ? Color.FromArgb(110, 110, 110)
                                               : Color.FromArgb(140, 140, 140);
                using (LinearGradientBrush silver = new LinearGradientBrush(
                    r, borderLight, borderDark, 45f))
                using (Pen pen = new Pen(silver, 1.5f))
                {
                    g.DrawPath(pen, p);
                }
            }

            float targetH = Height * 0.70f;
            float sy = targetH / 166f;
            float sx = sy * 1.12f;
            float ox = (Width - 112f * sx) / 2f - 82f * sx;
            float oy = (Height - 166f * sy) / 2f - 50f * sy;

            using (GraphicsPath mark = new GraphicsPath(FillMode.Alternate))
            {
                AddScaled(mark, new float[] { 82, 156, 194, 194, 158, 116, 116, 99, 82 },
                                new float[] { 50, 50, 84, 118, 154, 154, 196, 216, 196 },
                                ox, oy, sx, sy);
                AddScaled(mark, new float[] { 116, 148, 164, 164, 148, 116 },
                                new float[] { 82, 82, 96, 114, 128, 128 },
                                ox, oy, sx, sy);
                AddScaled(mark, new float[] { 194, 180, 194 },
                                new float[] { 96, 108, 120 },
                                ox, oy, sx, sy);
                Color inkTop = Theme.Light ? Color.FromArgb(0, 0, 0)
                                           : Color.FromArgb(255, 255, 255);
                Color inkBottom = Theme.Light ? Color.FromArgb(70, 70, 70)
                                              : Color.FromArgb(176, 178, 182);
                using (LinearGradientBrush ink = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    inkTop, inkBottom, 90f))
                {
                    g.FillPath(ink, mark);
                }
            }
        }

        private static void AddScaled(GraphicsPath p, float[] xs, float[] ys,
            float ox, float oy, float sx, float sy)
        {
            PointF[] pts = new PointF[xs.Length];
            for (int i = 0; i < xs.Length; i++)
                pts[i] = new PointF(ox + xs[i] * sx, oy + ys[i] * sy);
            p.AddPolygon(pts);
        }
    }

    internal sealed class Hairline : Control
    {
        public Hairline()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush baseLine = new SolidBrush(Theme.Alpha(30)))
                g.FillRectangle(baseLine, 0, 0, Width, 1);
            using (LinearGradientBrush line = new LinearGradientBrush(
                new Rectangle(0, 0, Math.Max(1, Width), 1),
                Theme.Alpha(0),
                Theme.Alpha(0), 0f))
            {
                ColorBlend blend = new ColorBlend(4);
                blend.Colors = new Color[] {
                    Theme.Alpha(0),
                    Theme.Alpha(110),
                    Theme.Alpha(34),
                    Theme.Alpha(0)
                };
                blend.Positions = new float[] { 0f, 0.14f, 0.6f, 1f };
                line.InterpolationColors = blend;
                g.FillRectangle(line, 0, 0, Width, 1);
            }
        }
    }

    internal sealed class HeaderPanel : Panel
    {
        public int ContentInset = 40;
        public int RuleWidth = 320;

        // 标题水印用的字体族：每帧 new FontFamily 会不断枚举 GDI 字体，这里只建一次
        private static FontFamily displayFamily;

        private static FontFamily DisplayFamily()
        {
            if (displayFamily == null)
            {
                try { displayFamily = new FontFamily("Bahnschrift"); } catch { }
            }
            return displayFamily;
        }

        public HeaderPanel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            FontFamily family = DisplayFamily();
            if (family != null)
            {
                try
                {
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddString("08", family, (int)FontStyle.Bold, 132f, Point.Empty,
                            StringFormat.GenericTypographic);
                        RectangleF b = gp.GetBounds();
                        float scale = Math.Min(1f, (Height - 26f) / Math.Max(1f, b.Height));
                        using (Matrix m = new Matrix())
                        {
                            m.Translate(-b.X, -b.Y);
                            m.Scale(scale, scale, MatrixOrder.Append);
                            gp.Transform(m);
                        }
                        RectangleF nb = gp.GetBounds();
                        GraphicsState st = g.Save();
                        g.TranslateTransform(Width - ContentInset - 2f - nb.Width, (Height - nb.Height) / 2f - 2f);
                        using (SolidBrush fb = new SolidBrush(Theme.Alpha(7)))
                            g.FillPath(fb, gp);
                        using (Pen pen = new Pen(Theme.Alpha(34), 1f))
                            g.DrawPath(pen, gp);
                        g.Restore(st);
                    }
                }
                catch { }
            }

            using (SolidBrush sb = new SolidBrush(Theme.Alpha(235)))
                g.FillRectangle(sb, ContentInset, 24, 2, 14);

            int ruleW = Math.Min(Math.Max(80, RuleWidth), Math.Max(80, Width - ContentInset * 2 - 40));
            using (LinearGradientBrush rule = new LinearGradientBrush(
                new Rectangle(ContentInset + 2, 132, ruleW, 1),
                Theme.Alpha(0),
                Theme.Alpha(0), 0f))
            {
                ColorBlend rb = new ColorBlend(3);
                rb.Colors = new Color[] {
                    Theme.Alpha(110),
                    Theme.Alpha(38),
                    Theme.Alpha(0)
                };
                rb.Positions = new float[] { 0f, 0.35f, 1f };
                rule.InterpolationColors = rb;
                g.FillRectangle(rule, ContentInset + 2, 132, ruleW, 1);
            }
            using (SolidBrush rs = new SolidBrush(Theme.Alpha(185)))
                g.FillRectangle(rs, ContentInset + 2, 132, 28, 1);

            using (LinearGradientBrush line = new LinearGradientBrush(
                new Rectangle(ContentInset, Height - 1, Math.Max(1, Width - ContentInset * 2), 1),
                Theme.Alpha(0),
                Theme.Alpha(0), 0f))
            {
                ColorBlend blend = new ColorBlend(4);
                blend.Colors = new Color[] {
                    Theme.Alpha(0),
                    Theme.Alpha(120),
                    Theme.Alpha(46),
                    Theme.Alpha(0)
                };
                blend.Positions = new float[] { 0f, 0.16f, 0.55f, 1f };
                line.InterpolationColors = blend;
                g.FillRectangle(line, ContentInset, Height - 1, Math.Max(1, Width - ContentInset * 2), 1);
            }
            using (SolidBrush dot = new SolidBrush(Theme.Alpha(150)))
                g.FillRectangle(dot, ContentInset, Height - 2, 54, 2);
        }
    }

    internal enum BtnKind
    {
        Primary,
        Secondary,
        Ghost
    }

    internal sealed class NeonButton : Control
    {
        public BtnKind Kind = BtnKind.Secondary;
        public int Radius = 4;
        public int IconKind = 0;
        private bool hover;
        private bool down;

        public NeonButton()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.Ui(10f, FontStyle.Regular);
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            down = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            down = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            bool primary = Kind == BtnKind.Primary;
            Color fill;
            Color border;
            Color text;
            bool glow = false;

            if (!Enabled)
            {
                fill = Theme.Alpha(8);
                border = Theme.Alpha(22);
                text = Theme.Alpha(95);
            }
            else if (primary)
            {
                fill = Theme.AccentA;
                border = Theme.Alpha(220);
                text = Theme.PrimaryText;
                glow = true;
            }
            else if (Kind == BtnKind.Ghost)
            {
                fill = Theme.Alpha(hover ? 10 : 2);
                border = Theme.Alpha(hover ? 36 : 14);
                text = hover ? Theme.Text : Theme.Muted;
            }
            else
            {
                fill = Theme.Alpha(down ? 3 : hover ? 14 : 5);
                border = hover ? Theme.Alpha(120) : Theme.Alpha(45);
                text = Theme.Text;
            }

            using (GraphicsPath p = DrawUtil.Round(r, Radius))
            {
                if (glow && primary)
                {
                    using (Pen halo = new Pen(Theme.Alpha(16), 12f)) g.DrawPath(halo, p);
                }
                if (glow)
                {
                    Color gc = Theme.Alpha(62);
                    using (Pen glowPen = new Pen(gc, 4f)) g.DrawPath(glowPen, p);
                }

                if (primary && Enabled)
                {
                    Color top;
                    Color bottom;
                    if (Theme.Light)
                    {
                        top = down ? Color.FromArgb(35, 35, 35)
                            : hover ? Color.FromArgb(0, 0, 0)
                            : Color.FromArgb(10, 10, 10);
                        bottom = down ? Color.FromArgb(60, 60, 60)
                                 : hover ? Color.FromArgb(15, 15, 15)
                                 : Color.FromArgb(30, 30, 30);
                    }
                    else
                    {
                        top = down ? Color.FromArgb(205, 205, 205)
                              : Color.FromArgb(255, 255, 255);
                        bottom = down ? Color.FromArgb(165, 165, 165)
                                 : hover ? Color.FromArgb(238, 238, 238)
                                 : Color.FromArgb(225, 225, 225);
                    }
                    using (LinearGradientBrush grad = new LinearGradientBrush(
                        new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), top, bottom, 90f))
                    {
                        g.FillPath(grad, p);
                    }
                    GraphicsState st = g.Save();
                    g.SetClip(p);
                    int glossH = Math.Max(8, Height / 2);
                    using (LinearGradientBrush gloss = new LinearGradientBrush(
                        new Rectangle(0, 0, Math.Max(1, Width), glossH),
                        Theme.Alpha(60), Theme.Alpha(0), 90f))
                    {
                        g.FillRectangle(gloss, 0, 0, Width, glossH);
                    }
                    g.Restore(st);
                    using (Pen pen = new Pen(border)) g.DrawPath(pen, p);
                    using (Pen hl = new Pen(Theme.Alpha(150)))
                        g.DrawLine(hl, Radius + 6, 1, Width - Radius - 6, 1);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                    using (Pen pen = new Pen(border)) g.DrawPath(pen, p);
                }
            }

            if (IconKind <= 0)
            {
                TextRenderer.DrawText(g, Text, Font, r, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                return;
            }

            Size ts = TextRenderer.MeasureText(g, Text, Font, new Size(2000, Height),
                TextFormatFlags.NoPadding);
            int iconSize = 16;
            int gap = 8;
            int total = iconSize + gap + ts.Width;
            int sx = Math.Max(6, (Width - total) / 2);
            int iy = (Height - iconSize) / 2;
            DrawGlyph(g, sx, iy, iconSize, text);
            Rectangle tr = new Rectangle(sx + iconSize + gap, 0,
                Math.Max(8, Width - (sx + iconSize + gap) - 4), Height);
            TextRenderer.DrawText(g, Text, Font, tr, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private void DrawGlyph(Graphics g, int x, int y, int s, Color color)
        {
            float cx = x + s / 2f;
            float cy = y + s / 2f;
            using (Pen pen = new Pen(color, 1.5f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (IconKind == 1) // download
                {
                    g.DrawLine(pen, cx, y + 1.5f, cx, y + s - 5f);
                    g.DrawLines(pen, new PointF[] {
                        new PointF(cx - 4.6f, y + s - 9.4f),
                        new PointF(cx, y + s - 4.6f),
                        new PointF(cx + 4.6f, y + s - 9.4f)
                    });
                    g.DrawLine(pen, x + 2f, y + s - 1.5f, x + s - 2f, y + s - 1.5f);
                }
                else if (IconKind == 2) // list
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float ly = y + 3.5f + i * 4.6f;
                        g.DrawLine(pen, x + 5f, ly, x + s - 1f, ly);
                        using (SolidBrush b = new SolidBrush(color))
                            g.FillEllipse(b, x + 1f, ly - 1.3f, 2.6f, 2.6f);
                    }
                }
                else if (IconKind == 3) // stop
                {
                    g.DrawRectangle(pen, cx - 4.2f, cy - 4.2f, 8.4f, 8.4f);
                }
                else if (IconKind == 4) // folder
                {
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddLines(new PointF[] {
                            new PointF(x + 1f, y + 3.5f),
                            new PointF(cx - 1.4f, y + 3.5f),
                            new PointF(cx + 0.6f, y + 5.6f),
                            new PointF(x + s - 1f, y + 5.6f),
                            new PointF(x + s - 1f, y + s - 2.5f),
                            new PointF(x + 1f, y + s - 2.5f)
                        });
                        p.CloseFigure();
                        g.DrawPath(pen, p);
                    }
                }
                else if (IconKind == 5) // copy
                {
                    g.DrawRectangle(pen, x + 5f, y + 1.5f, s - 7f, s - 7f);
                    g.DrawLines(pen, new PointF[] {
                        new PointF(x + 1.5f, y + 5f),
                        new PointF(x + 1.5f, y + s - 1.5f),
                        new PointF(x + s - 5f, y + s - 1.5f)
                    });
                }
                else if (IconKind == 7) // search
                {
                    g.DrawEllipse(pen, x + 1f, y + 1f, s - 6.5f, s - 6.5f);
                    g.DrawLine(pen, x + s - 6f, y + s - 6f, x + s - 1f, y + s - 1f);
                }
                else if (IconKind == 8) // clear
                {
                    g.DrawLine(pen, x + 3f, y + 3f, x + s - 3f, y + s - 3f);
                    g.DrawLine(pen, x + s - 3f, y + 3f, x + 3f, y + s - 3f);
                }
                else if (IconKind == 9) // install to device
                {
                    g.DrawRectangle(pen, cx - 3.8f, y + 1.2f, 7.6f, s - 2.4f);
                    g.DrawLine(pen, cx - 1.6f, y + 3f, cx + 1.6f, y + 3f);
                    g.DrawLine(pen, cx, y + 5f, cx, y + s - 6.2f);
                    g.DrawLines(pen, new PointF[] {
                        new PointF(cx - 2.8f, y + s - 9f),
                        new PointF(cx, y + s - 5.8f),
                        new PointF(cx + 2.8f, y + s - 9f)
                    });
                }
            }
        }
    }

    internal sealed class FieldPanel : Panel
    {
        public readonly TextBox Input;
        public int Radius = 12;
        private bool focused;
        private int leadingIcon;

        public FieldPanel(string cue, int width, int height)
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(width, height);

            Input = new TextBox();
            Input.BorderStyle = BorderStyle.None;
            Input.BackColor = Theme.SurfaceAlt;
            Input.ForeColor = Theme.Text;
            Input.Font = Theme.Ui(11f, FontStyle.Regular);
            Input.Width = width - 28;
            Input.Location = new Point(14, 8);
            Input.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(Input);

            Input.GotFocus += delegate { focused = true; Invalidate(); };
            Input.LostFocus += delegate { focused = false; Invalidate(); };
            Click += delegate { Input.Focus(); };
            if (!string.IsNullOrEmpty(cue)) SetCue(cue);
        }

        public void SetLeadingIcon(int kind)
        {
            leadingIcon = kind;
            LayoutInput();
            Invalidate();
        }

        public void ApplyTheme()
        {
            Input.BackColor = Theme.SurfaceAlt;
            Input.ForeColor = Theme.Text;
            Invalidate();
        }

        private void LayoutInput()
        {
            if (Input == null) return;
            int left = leadingIcon == 0 ? 14 : 46;
            Input.Location = new Point(left, (Height - Input.PreferredHeight) / 2);
            Input.Width = Math.Max(20, Width - left - 14);
        }

        public void SetCue(string text)
        {
            try { NativeMethods.SendMessage(Input.Handle, 0x1501, (IntPtr)1, text); }
            catch { }
        }

        public string Value
        {
            get { return Input.Text; }
            set { Input.Text = value; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutInput();
        }

        private void DrawLeadingIcon(Graphics g)
        {
            if (leadingIcon == 0) return;
            float cy = Height / 2f;
            float x = 19f;
            using (Pen pen = new Pen(Theme.Alpha(150), 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (leadingIcon == 1)
                {
                    g.DrawEllipse(pen, x, cy - 7f, 9.5f, 9.5f);
                    g.DrawLine(pen, x + 8.2f, cy + 1.8f, x + 13.5f, cy + 7f);
                }
                else if (leadingIcon == 3)
                {
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddLines(new PointF[] {
                            new PointF(x - 1f, cy - 6f),
                            new PointF(x + 4.5f, cy - 6f),
                            new PointF(x + 6.5f, cy - 3.5f),
                            new PointF(x + 13f, cy - 3.5f),
                            new PointF(x + 13f, cy + 6f),
                            new PointF(x - 1f, cy + 6f)
                        });
                        p.CloseFigure();
                        g.DrawPath(pen, p);
                    }
                }
                else if (leadingIcon == 4)
                {
                    using (Pen p2 = new Pen(Theme.Alpha(235), 2f))
                    {
                        p2.StartCap = LineCap.Round;
                        p2.EndCap = LineCap.Round;
                        p2.LineJoin = LineJoin.Round;
                        g.DrawLines(p2, new PointF[] {
                            new PointF(x, cy - 6f),
                            new PointF(x + 6f, cy),
                            new PointF(x, cy + 6f)
                        });
                        using (SolidBrush sb = new SolidBrush(Theme.Alpha(120)))
                            g.FillRectangle(sb, x + 11f, cy + 5f, 6f, 2f);
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = DrawUtil.Round(r, Radius))
            {
                if (focused)
                {
                    using (Pen glow = new Pen(Theme.Alpha(38), 5f))
                        g.DrawPath(glow, p);
                }
                Color fieldTop = Theme.Light ? Color.FromArgb(255, 255, 255)
                                             : Color.FromArgb(20, 21, 24);
                Color fieldBottom = Theme.Light ? Color.FromArgb(246, 247, 248)
                                                : Color.FromArgb(10, 11, 12);
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    fieldTop, fieldBottom, 90f))
                {
                    g.FillPath(b, p);
                }
                using (Pen pen = new Pen(focused ? Theme.Alpha(235)
                                                 : Theme.Alpha(58),
                                         focused ? 1.4f : 1f))
                {
                    g.DrawPath(pen, p);
                }
            }
            DrawLeadingIcon(g);
            using (Pen hl = new Pen(Theme.Alpha(50)))
            {
                g.DrawLine(hl, 12, 1, Math.Max(12, Width - 12), 1);
            }
        }
    }

    internal sealed class MarqueeBar : Control
    {
        private readonly Timer timer;
        private float pos = -0.25f;
        public int Radius = 3;
        public bool Determinate;
        public int Value;

        public MarqueeBar()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 6;
            Visible = false;
            timer = new Timer();
            timer.Interval = 33;
            timer.Tick += delegate
            {
                pos += 0.018f;
                if (pos > 1.25f) pos = -0.25f;
                Invalidate();
            };
        }

        public void StartAnim()
        {
            Determinate = false;
            Visible = true;
            pos = -0.25f;
            timer.Start();
            Invalidate();
        }

        public void SetIndeterminate()
        {
            StartAnim();
        }

        public void SetProgress(int pct)
        {
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            Determinate = true;
            Value = pct;
            Visible = true;
            timer.Stop();
            Invalidate();
        }

        public void StopAnim()
        {
            timer.Stop();
            Determinate = false;
            Value = 0;
            Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = DrawUtil.Round(track, Radius))
            {
                using (SolidBrush b = new SolidBrush(Theme.Alpha(14))) g.FillPath(b, p);
                if (Determinate)
                {
                    int fill = (int)((Width - 1) * (Value / 100f));
                    if (fill > 0)
                    {
                        using (LinearGradientBrush grad = new LinearGradientBrush(
                            new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height)),
                            Theme.AccentA, Theme.AccentB, 0f))
                        {
                            g.SetClip(p);
                            g.FillRectangle(grad, 0, 0, fill, Height);
                            g.ResetClip();
                        }
                    }
                    return;
                }
                int segW = Math.Max(40, Width / 3);
                Rectangle seg = new Rectangle((int)(pos * Width), 0, segW, Height);
                using (LinearGradientBrush grad = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height)),
                    Theme.AccentA, Theme.AccentB, 0f))
                {
                    ColorBlend blend = new ColorBlend(4);
                    blend.Colors = new Color[] {
                        Theme.Alpha(0),
                        Theme.Alpha(255),
                        Theme.Alpha(190),
                        Theme.Alpha(0)
                    };
                    blend.Positions = new float[] { 0f, 0.3f, 0.7f, 1f };
                    grad.InterpolationColors = blend;
                    g.SetClip(p);
                    g.FillRectangle(grad, seg);
                    g.ResetClip();
                }
            }
        }
    }

    internal sealed class SectionHead : Control
    {
        private string caption = "";
        private string index = "";
        private readonly Font idxFont = new Font("Consolas", 8.5f, FontStyle.Bold);
        private readonly Font capFont = Theme.Ui(11f, FontStyle.Bold);
        private readonly Font hintFont = new Font("Consolas", 8f);
        public int RightInset = 10;
        public string Hint = "";

        public SectionHead()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 26;
        }

        public string Caption
        {
            get { return caption; }
            set { caption = value ?? ""; Invalidate(); }
        }

        public string Index
        {
            get { return index; }
            set { index = value ?? ""; Invalidate(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { idxFont.Dispose(); capFont.Dispose(); hintFont.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            if (!string.IsNullOrEmpty(index))
            {
                TextRenderer.DrawText(g, index, idxFont,
                    new Rectangle(0, 0, 26, Height), Theme.Alpha(138),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            Size cs = TextRenderer.MeasureText(g, caption, capFont,
                new Size(2000, Height), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, caption, capFont,
                new Point(30, (Height - capFont.Height) / 2),
                Theme.Text, TextFormatFlags.NoPadding);

            int x1 = 30 + cs.Width + 18;
            int x2 = Width - RightInset;
            int y = Height / 2;
            if (Hint.Length > 0)
            {
                TextRenderer.DrawText(g, Hint, hintFont,
                    new Rectangle(x2 + 14, 0, Math.Max(0, Width - x2 - 22), Height),
                    Theme.Alpha(122),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (x2 > x1 + 26)
            {
                using (Pen p = new Pen(Theme.Alpha(32), 1f))
                    g.DrawLine(p, x1, y, x2, y);
                using (Pen p = new Pen(Theme.Alpha(150), 1f))
                    g.DrawLine(p, x1, y, x1 + 16, y);
                using (Pen p = new Pen(Theme.Alpha(72), 1f))
                {
                    g.DrawLine(p, x2 - 9, y - 3, x2 - 9, y + 3);
                    g.DrawLine(p, x2 - 4, y - 3, x2 - 4, y + 3);
                    g.DrawLine(p, x2 + 1, y - 3, x2 + 1, y + 3);
                }
            }
        }
    }

    internal sealed class ConsoleHeader : Control
    {
        private readonly Font mono = new Font("Consolas", 8f);

        public ConsoleHeader()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 28;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) mono.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cy = Height / 2 - 1;

            using (SolidBrush b = new SolidBrush(Theme.Alpha(86)))
                g.FillRectangle(b, 16, cy - 2, 4, 4);
            using (SolidBrush b = new SolidBrush(Theme.Alpha(52)))
                g.FillRectangle(b, 25, cy - 2, 4, 4);
            using (SolidBrush b = new SolidBrush(Theme.Alpha(28)))
                g.FillRectangle(b, 34, cy - 2, 4, 4);

            TextRenderer.DrawText(g, "apkeep  ·  stdout", mono,
                new Rectangle(50, 0, 240, Height), Theme.Alpha(118),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            Size rs = TextRenderer.MeasureText(g, "UTF-8   /   ANSI", mono,
                new Size(400, Height), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "UTF-8   /   ANSI", mono,
                new Rectangle(Width - 16 - rs.Width, 0, rs.Width, Height),
                Theme.Alpha(74),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            using (Pen p = new Pen(Theme.Alpha(30), 1f))
                g.DrawLine(p, 14, Height - 1, Width - 14, Height - 1);
        }
    }

    internal sealed class SideRail : Panel
    {
        private readonly Font brandFont = new Font("Bahnschrift", 10f, FontStyle.Bold);
        private readonly Font versionFont = new Font("Consolas", 7.5f, FontStyle.Regular);

        public SideRail()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { brandFont.Dispose(); versionFont.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using (LinearGradientBrush edge = new LinearGradientBrush(
                new Rectangle(Width - 1, 0, Math.Max(1, 1), Math.Max(2, Height)),
                Theme.Alpha(0), Theme.Alpha(0), 90f))
            {
                ColorBlend blend = new ColorBlend(4);
                blend.Colors = new Color[] {
                    Theme.Alpha(0),
                    Theme.Alpha(52),
                    Theme.Alpha(52),
                    Theme.Alpha(0)
                };
                blend.Positions = new float[] { 0f, 0.12f, 0.86f, 1f };
                edge.InterpolationColors = blend;
                g.FillRectangle(edge, Width - 1, 0, 1, Height);
            }

            int top = 140;
            int bottom = Height - 190;
            for (int y = top; y < bottom; y += 9)
            {
                bool major = ((y - top) % 45) == 0;
                int len = major ? 7 : 4;
                int alpha = major ? 46 : 22;
                using (Pen p = new Pen(Color.FromArgb(alpha, 255, 255, 255), 1f))
                    g.DrawLine(p, Width - 1 - len, y, Width - 1, y);
            }

            int mx = Width / 2;
            int my = Height / 2;
            using (Pen p = new Pen(Theme.Alpha(30), 1f))
            {
                g.DrawLine(p, mx - 6, my, mx + 6, my);
                g.DrawLine(p, mx, my - 6, mx, my + 6);
            }

            using (SolidBrush b = new SolidBrush(Theme.Alpha(72)))
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(41, Height - 30);
                g.RotateTransform(-90);
                g.DrawString("A P K   P R E D A T O R", brandFont, b, 0, 0);
                g.Restore(st);

                using (SolidBrush vb = new SolidBrush(Theme.Alpha(82)))
                {
                    GraphicsState st2 = g.Save();
                    g.TranslateTransform(59, Height - 30);
                    g.RotateTransform(-90);
                    g.DrawString("V 8 . 0   /   2 0 2 6", versionFont, vb, 0, 0);
                    g.Restore(st2);
                }
            }
        }
    }

    internal sealed class ChromeBar : Panel
    {
        private readonly Font mono = new Font("Consolas", 8f);
        private readonly Font monoSmall = new Font("Consolas", 7.5f);

        public ChromeBar()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 32;
            Cursor = Cursors.Default;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { mono.Dispose(); monoSmall.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Form f = FindForm();
            if (f == null) return;
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            MainForm mf = FindForm() as MainForm;
            if (mf != null) mf.ToggleMaximize();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (SolidBrush sq = new SolidBrush(Theme.Alpha(200)))
                g.FillRectangle(sq, 18, 13, 6, 6);
            TextRenderer.DrawText(g, "APK PREDATOR", mono,
                new Rectangle(32, 0, 200, Height), Theme.Alpha(142),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "//  ACQUISITION TERMINAL", monoSmall,
                new Rectangle(126, 0, 240, Height), Theme.Alpha(70),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int cx = Width - 190;
            if (cx > 220)
            {
                using (Pen p = new Pen(Theme.Alpha(24), 1f))
                    g.DrawLine(p, cx, 10, cx, Height - 10);
            }

            using (Pen p = new Pen(Theme.Alpha(28), 1f))
                g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    internal sealed class ChromeButton : Control
    {
        public int Kind = 0;
        public bool Maxed = false;
        private bool hover;

        public ChromeButton()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Size = new Size(46, 32);
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = Width / 2;
            int cy = Height / 2;
            bool close = Kind == 2;

            if (hover)
            {
                using (SolidBrush b = new SolidBrush(close
                    ? Theme.Alpha(235)
                    : Theme.Alpha(15)))
                {
                    g.FillRectangle(b, 0, 0, Width, Height);
                }
            }

            Color ink = close && hover
                ? (Theme.Light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(10, 10, 10))
                : Theme.Alpha(196);
            using (Pen p = new Pen(ink, 1.2f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (Kind == 0)
                {
                    g.DrawLine(p, cx - 5, cy, cx + 5, cy);
                }
                else if (Kind == 1)
                {
                    if (Maxed)
                    {
                        g.DrawRectangle(p, cx - 4, cy - 5, 7, 7);
                        g.DrawRectangle(p, cx - 1, cy - 2, 7, 7);
                    }
                    else
                    {
                        g.DrawRectangle(p, cx - 5, cy - 5, 10, 10);
                    }
                }
                else
                {
                    g.DrawLine(p, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                    g.DrawLine(p, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
                }
            }
        }
    }

    internal sealed class BufferedListBox : ListBox
    {
        public BufferedListBox()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }
    }

    /// <summary>管理用户自己添加的直链下载源。</summary>
    internal sealed class SourceDialog : Form
    {
        private readonly bool zh;
        private readonly List<CustomSource> items = new List<CustomSource>();
        private readonly Font nameFont = Theme.Ui(10f, FontStyle.Bold);
        private readonly Font pathFont = new Font("Consolas", 8.5f, FontStyle.Regular);
        private BufferedListBox list;
        private FieldPanel nameField;
        private FieldPanel urlField;
        private Label status;
        private NeonButton saveBtn;
        private NeonButton delBtn;
        private bool filling;

        public SourceDialog(bool zh)
        {
            this.zh = zh;
            Build();
            LoadItems();
        }

        private string L(string a, string b)
        {
            return zh ? a : b;
        }

        private void Build()
        {
            Text = L("下载源", "Download Sources");
            ClientSize = new Size(668, 546);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            DoubleBuffered = true;
            KeyPreview = true;

            Label title = new Label();
            title.Text = L("自定义下载源", "Custom download sources");
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.Font = Theme.Ui(17f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 18);

            Label sub = new Label();
            sub.Text = L("自定义源排在最前；其后自动回退 应用宝 → 豌豆荚 → F-Droid → APKPure / Aptoide",
                         "Custom sources come first; then Tencent MyApp → Wandoujia → F-Droid → APKPure / Aptoide");
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.Transparent;
            sub.Font = Theme.Ui(9f, FontStyle.Regular);
            sub.AutoSize = true;
            sub.Location = new Point(26, 50);

            list = new BufferedListBox();
            list.Location = new Point(24, 82);
            list.Size = new Size(620, 176);
            list.BackColor = Theme.Surface;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = Theme.Ui(9.75f, FontStyle.Regular);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 46;
            list.IntegralHeight = false;
            list.DrawItem += DrawItem;
            list.SelectedIndexChanged += delegate { FillFields(); };
            Shared.OnEnterKey(list, SaveEntry);

            Label hint = new Label();
            hint.Text = L("模板用 {pkg} 代表包名、{ver} 代表版本；可以直接返回 APK 或 302 跳转，也可以返回含 url / download_url / path 的 JSON",
                          "Use {pkg} for the package and {ver} for the version; the URL may return an APK, redirect to one, or return JSON with url / download_url / path");
            hint.ForeColor = Theme.Alpha(140);
            hint.BackColor = Color.Transparent;
            hint.Font = Theme.Ui(8.5f, FontStyle.Regular);
            hint.AutoSize = false;
            hint.Size = new Size(620, 38);
            hint.Location = new Point(26, 264);

            nameField = new FieldPanel(L("源名称，例如 自建镜像", "Source name, e.g. My mirror"), 620, 44);
            nameField.Location = new Point(24, 306);
            nameField.Input.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                urlField.Input.Focus();
            };

            urlField = new FieldPanel("https://mirror.example.com/apk/{pkg}.json", 620, 44);
            urlField.Location = new Point(24, 358);
            Shared.OnEnterKey(urlField.Input, SaveEntry);

            status = new Label();
            status.Text = L("内置源：应用宝 → 豌豆荚 → F-Droid（清华镜像）→ APKPure → Aptoide；最新版优先国内源。",
                            "Built-ins: Tencent MyApp → Wandoujia → F-Droid (TUNA) → APKPure → Aptoide; latest versions prefer China sources.");
            status.ForeColor = Theme.Muted;
            status.BackColor = Color.Transparent;
            status.Font = Theme.Ui(9f, FontStyle.Regular);
            status.AutoSize = false;
            status.Size = new Size(620, 40);
            status.Location = new Point(26, 410);

            delBtn = new NeonButton();
            delBtn.Kind = BtnKind.Ghost;
            delBtn.Text = L("删除选中", "Delete");
            delBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            delBtn.Size = new Size(112, 34);
            delBtn.BackColor = Color.Transparent;
            delBtn.Location = new Point(24, 486);
            delBtn.Click += delegate { DeleteEntry(); };

            NeonButton close = new NeonButton();
            close.Kind = BtnKind.Secondary;
            close.Text = L("关闭", "Close");
            close.Font = Theme.Ui(9.5f, FontStyle.Regular);
            close.Size = new Size(96, 34);
            close.BackColor = Color.Transparent;
            close.Location = new Point(408, 486);
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            saveBtn = new NeonButton();
            saveBtn.Kind = BtnKind.Primary;
            saveBtn.Text = L("添加 / 保存", "Add / Save");
            saveBtn.Font = Theme.Ui(9.5f, FontStyle.Bold);
            saveBtn.Size = new Size(116, 34);
            saveBtn.BackColor = Color.Transparent;
            saveBtn.Location = new Point(516, 486);
            saveBtn.Click += delegate { SaveEntry(); };

            Controls.Add(title);
            Controls.Add(sub);
            Controls.Add(list);
            Controls.Add(hint);
            Controls.Add(nameField);
            Controls.Add(urlField);
            Controls.Add(status);
            Controls.Add(delBtn);
            Controls.Add(close);
            Controls.Add(saveBtn);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogChrome.Apply(this, list);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            GlassBackdrop.Paint(e.Graphics, ClientRectangle);
        }

        private void LoadItems()
        {
            items.Clear();
            items.AddRange(CustomSources.Load());
            FillList();
        }

        private void FillList()
        {
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                for (int i = 0; i < items.Count; i++) list.Items.Add(items[i]);
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            }
            finally { list.EndUpdate(); }
            delBtn.Enabled = items.Count > 0;
        }

        private void FillFields()
        {
            if (filling) return;
            int index = list.SelectedIndex;
            if (index < 0 || index >= items.Count) return;
            filling = true;
            try
            {
                nameField.Value = items[index].Name;
                urlField.Value = items[index].Template;
            }
            finally { filling = false; }
        }

        private void SaveEntry()
        {
            string name = nameField.Value.Trim();
            string url = urlField.Value.Trim();
            if (name.Length == 0)
            {
                SetStatus(L("请先填写源名称。", "Enter a source name first."), Theme.Red);
                nameField.Input.Focus();
                return;
            }
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                SetStatus(L("URL 模板必须以 http:// 或 https:// 开头。",
                            "The URL template must start with http:// or https://"), Theme.Red);
                urlField.Input.Focus();
                return;
            }
            if (url.IndexOf("{pkg}", StringComparison.OrdinalIgnoreCase) < 0 &&
                url.IndexOf("{package}", StringComparison.OrdinalIgnoreCase) < 0)
            {
                SetStatus(L("URL 模板里要用 {pkg} 代表包名。",
                            "Use {pkg} in the URL template for the package name."), Theme.Red);
                urlField.Input.Focus();
                return;
            }

            int index = CustomSources.IndexOf(items, name);
            if (index >= 0)
            {
                items[index].Name = name;
                items[index].Template = url;
            }
            else
            {
                if (items.Count >= CustomSources.MaxCount)
                {
                    SetStatus(L("最多只能添加 " + CustomSources.MaxCount + " 个源。",
                                "At most " + CustomSources.MaxCount + " sources can be added."), Theme.Red);
                    return;
                }
                CustomSource cs = new CustomSource();
                cs.Name = name;
                cs.Template = url;
                items.Add(cs);
                index = items.Count - 1;
            }

            CustomSources.Save(items);
            FillList();
            if (index >= 0 && index < list.Items.Count)
            {
                list.SelectedIndex = index;
                list.Focus();
            }
            SetStatus(L("已保存「" + name + "」。", "Saved \"" + name + "\"."), Theme.Green);
        }

        private void DeleteEntry()
        {
            int index = list.SelectedIndex;
            if (index < 0 || index >= items.Count) return;
            string name = items[index].Name;
            items.RemoveAt(index);
            CustomSources.Save(items);
            LoadItems();
            nameField.Value = "";
            urlField.Value = "";
            SetStatus(L("已删除「" + name + "」。", "Removed \"" + name + "\"."), Theme.Green);
        }

        private void SetStatus(string text, Color color)
        {
            status.Text = text ?? "";
            status.ForeColor = color;
            status.Invalidate();
        }

        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush back = new SolidBrush(sel ? Theme.Alpha(30) : Theme.Surface))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }
            if (sel)
            {
                using (SolidBrush accent = new SolidBrush(Theme.Alpha(220)))
                {
                    e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 8, 2, e.Bounds.Height - 16);
                }
            }

            string name = items[e.Index].Name;
            string template = items[e.Index].Template;
            TextRenderer.DrawText(e.Graphics, name, nameFont,
                new Rectangle(e.Bounds.X + 14, e.Bounds.Y + 6, e.Bounds.Width - 28, 20),
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(e.Graphics, template, pathFont,
                new Rectangle(e.Bounds.X + 14, e.Bounds.Y + 24, e.Bounds.Width - 28, 18),
                sel ? Theme.Alpha(200) : Theme.Alpha(150),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class DeviceDialog : Form
    {
        private readonly List<AdbDevice> devices;
        private readonly bool zh;
        private BufferedListBox list;

        public AdbDevice Selected;

        public DeviceDialog(List<AdbDevice> devices, bool zh)
        {
            this.devices = devices ?? new List<AdbDevice>();
            this.zh = zh;
            Build();
        }

        private string L(string a, string b)
        {
            return zh ? a : b;
        }

        private void Build()
        {
            Text = L("选择安卓设备", "Select Android Device");
            ClientSize = new Size(460, 286);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            DoubleBuffered = true;

            Label title = new Label();
            title.Text = L("检测到多个安卓设备", "Multiple Android devices found");
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.Font = Theme.Ui(17f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 20);

            Label sub = new Label();
            sub.Text = L("选择安装目标，然后点击安装", "Choose an install target");
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.Transparent;
            sub.Font = Theme.Ui(9f, FontStyle.Regular);
            sub.AutoSize = true;
            sub.Location = new Point(26, 52);

            list = new BufferedListBox();
            list.Location = new Point(24, 80);
            list.Size = new Size(412, 140);
            list.BackColor = Theme.Surface;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = Theme.Ui(9.75f, FontStyle.Regular);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 36;
            list.IntegralHeight = false;
            list.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                using (SolidBrush b = new SolidBrush(sel
                    ? Theme.Alpha(30)
                    : Theme.Surface))
                {
                    e.Graphics.FillRectangle(b, e.Bounds);
                }
                TextRenderer.DrawText(e.Graphics, Convert.ToString(list.Items[e.Index]),
                    list.Font, new Rectangle(e.Bounds.X + 14, e.Bounds.Y, e.Bounds.Width - 28, e.Bounds.Height),
                    sel ? Theme.Text : Theme.LogText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            };
            for (int i = 0; i < devices.Count; i++) list.Items.Add(devices[i]);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            list.DoubleClick += delegate { AcceptSelection(); };
            Shared.OnEnterKey(list, AcceptSelection);

            NeonButton cancel = new NeonButton();
            cancel.Kind = BtnKind.Secondary;
            cancel.Text = L("取消", "Cancel");
            cancel.Font = Theme.Ui(9.5f, FontStyle.Regular);
            cancel.Size = new Size(90, 34);
            cancel.BackColor = Color.Transparent;
            cancel.Location = new Point(244, 236);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            NeonButton install = new NeonButton();
            install.Kind = BtnKind.Primary;
            install.Text = L("安装", "Install");
            install.Font = Theme.Ui(9.5f, FontStyle.Bold);
            install.Size = new Size(100, 34);
            install.BackColor = Color.Transparent;
            install.Location = new Point(342, 236);
            install.Click += delegate { AcceptSelection(); };

            Controls.Add(title);
            Controls.Add(sub);
            Controls.Add(list);
            Controls.Add(cancel);
            Controls.Add(install);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogChrome.Apply(this, list);
        }

        private void AcceptSelection()
        {
            if (list.SelectedIndex < 0) return;
            Selected = devices[list.SelectedIndex];
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class InstallerDialog : Form
    {
        private readonly List<InstallerOption> options;
        private readonly List<AdbDevice> devices;
        private readonly bool zh;
        private readonly string adb;
        private readonly bool apkStartFound;
        private readonly bool myAppFound;
        private readonly Font groupFont;
        private readonly Font descFont;
        private BufferedListBox list;
        private NeonButton getBtn;

        public InstallerOption Selected;

        public InstallerDialog(bool zh, string selectedId)
        {
            this.zh = zh;
            try { adb = AdbTool.FindAdb(); }
            catch { adb = null; }
            try { apkStartFound = ApkStartTool.FindExecutable() != null || ApkStartTool.HasApkStartAssociation(); }
            catch { apkStartFound = false; }
            try { myAppFound = MyAppTool.IsInstalled(); }
            catch { myAppFound = false; }

            devices = new List<AdbDevice>();
            if (!string.IsNullOrEmpty(adb))
            {
                try
                {
                    List<AdbDevice> found = AdbTool.Devices(adb);
                    for (int i = 0; i < found.Count; i++)
                        if (found[i].State == "device") devices.Add(found[i]);
                }
                catch { }
            }
            options = FilterOptions(InstallerCatalog.All());
            groupFont = new Font("Consolas", 8f, FontStyle.Bold);
            descFont = Theme.Ui(8.5f, FontStyle.Regular);
            Build(selectedId);
        }

        private List<InstallerOption> FilterOptions(List<InstallerOption> all)
        {
            List<InstallerOption> visible = new List<InstallerOption>();
            bool hasEmulator = false;
            bool hasPhone = false;
            for (int i = 0; i < devices.Count; i++)
            {
                string serial = devices[i].Serial ?? "";
                if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) ||
                    serial.StartsWith("127.0.0.1:", StringComparison.OrdinalIgnoreCase) ||
                    serial.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase) ||
                    serial.StartsWith("192.168.56.", StringComparison.OrdinalIgnoreCase))
                    hasEmulator = true;
                else
                    hasPhone = true;
            }

            for (int i = 0; i < all.Count; i++)
            {
                InstallerOption o = all[i];
                bool show = false;
                if (o.Id == "adb-auto")
                    show = !string.IsNullOrEmpty(adb);
                else if (o.Kind == InstallerKind.ApkStart)
                    show = apkStartFound;
                else if (o.Kind == InstallerKind.DragDrop)
                    show = hasEmulator;
                else if (o.Kind == InstallerKind.Adb)
                {
                    if (string.IsNullOrEmpty(adb)) continue;
                    if (o.Id == "adb-yyb")
                    {
                        show = myAppFound;
                    }
                    else if (o.Id == "adb-phone")
                    {
                        show = hasPhone;
                    }
                    else
                    {
                        for (int d = 0; d < devices.Count; d++)
                        {
                            if (AdbTool.MatchesProfile(o.Id, devices[d]))
                            {
                                show = true;
                                break;
                            }
                        }
                    }
                }
                else if (o.Kind == InstallerKind.DeviceApp && devices.Count > 0 && o.Packages != null)
                {
                    for (int d = 0; d < devices.Count && !show; d++)
                    {
                        for (int p = 0; p < o.Packages.Length; p++)
                        {
                            if (AdbTool.PackageExists(adb, devices[d].Serial, o.Packages[p]))
                            {
                                show = true;
                                break;
                            }
                        }
                    }
                }
                if (show) visible.Add(o);
            }
            return visible;
        }

        private string L(string a, string b)
        {
            return zh ? a : b;
        }

        private void Build(string selectedId)
        {
            Text = L("选择安装器", "Choose Installer");
            int listHeight = Math.Min(432, Math.Max(120, options.Count * 54 + 8));
            int buttonY = 80 + listHeight + 52;
            ClientSize = new Size(560, buttonY + 58);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            DoubleBuffered = true;
            KeyPreview = true;

            Label title = new Label();
            title.Text = L("安装器目录", "Installer catalog");
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.Font = Theme.Ui(17f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 18);

            Label sub = new Label();
            sub.Text = L("安装包将交给所选安装器或安卓设备执行",
                         "Hand the APK to the selected installer or Android device");
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.Transparent;
            sub.Font = Theme.Ui(9f, FontStyle.Regular);
            sub.AutoSize = true;
            sub.Location = new Point(26, 50);

            list = new BufferedListBox();
            list.Location = new Point(24, 80);
            list.Size = new Size(512, listHeight);
            list.BackColor = Theme.Surface;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = Theme.Ui(9.75f, FontStyle.Regular);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 54;
            list.IntegralHeight = false;
            list.DrawItem += DrawItem;
            for (int i = 0; i < options.Count; i++) list.Items.Add(options[i]);
            list.SelectedIndexChanged += delegate { UpdateGetButton(); };
            list.DoubleClick += delegate { AcceptSelection(); };
            Shared.OnEnterKey(list, AcceptSelection);

            int selected = 0;
            for (int i = 0; i < options.Count; i++)
            {
                if (string.Equals(options[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
                {
                    selected = i;
                    break;
                }
            }
            if (list.Items.Count > 0) list.SelectedIndex = selected;

            Label hint = new Label();
            hint.Text = L("仅显示已检测到的安装器；未安装的模拟器可点左下角「下载模拟器」",
                          "Detected installers only; use \"Download emulators\" for missing ones");
            hint.ForeColor = Theme.Alpha(140);
            hint.BackColor = Color.Transparent;
            hint.Font = Theme.Ui(8.5f, FontStyle.Regular);
            hint.AutoSize = true;
            hint.Location = new Point(26, 80 + listHeight + 16);

            getBtn = new NeonButton();
            getBtn.Kind = BtnKind.Ghost;
            getBtn.Text = L("查看官网", "Official page");
            getBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            getBtn.Size = new Size(112, 34);
            getBtn.BackColor = Color.Transparent;
            getBtn.Location = new Point(24, buttonY);
            getBtn.Click += delegate { OpenSelectedUrl(); };

            NeonButton downloadBtn = new NeonButton();
            downloadBtn.Kind = BtnKind.Ghost;
            downloadBtn.Text = L("下载模拟器", "Download emulators");
            downloadBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            downloadBtn.Size = new Size(160, 34);
            downloadBtn.BackColor = Color.Transparent;
            downloadBtn.Location = new Point(144, buttonY);
            downloadBtn.Click += delegate
            {
                using (EmulatorDownloadDialog dlg = new EmulatorDownloadDialog(zh))
                    dlg.ShowDialog(this);
            };

            NeonButton cancel = new NeonButton();
            cancel.Kind = BtnKind.Secondary;
            cancel.Text = L("取消", "Cancel");
            cancel.Font = Theme.Ui(9.5f, FontStyle.Regular);
            cancel.Size = new Size(90, 34);
            cancel.BackColor = Color.Transparent;
            cancel.Location = new Point(330, buttonY);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            NeonButton install = new NeonButton();
            install.Kind = BtnKind.Primary;
            install.Text = L("使用此安装器", "Install");
            install.Font = Theme.Ui(9.5f, FontStyle.Bold);
            install.Size = new Size(116, 34);
            install.BackColor = Color.Transparent;
            install.Location = new Point(420, buttonY);
            install.Click += delegate { AcceptSelection(); };

            Controls.Add(title);
            Controls.Add(sub);
            Controls.Add(list);
            Controls.Add(hint);
            Controls.Add(getBtn);
            Controls.Add(downloadBtn);
            Controls.Add(cancel);
            Controls.Add(install);
            UpdateGetButton();
        }

        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= options.Count) return;
            InstallerOption o = options[e.Index];
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush back = new SolidBrush(sel
                ? Theme.Alpha(30)
                : Theme.Surface))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }
            if (sel)
            {
                using (SolidBrush accent = new SolidBrush(Theme.Alpha(220)))
                {
                    e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 8, 2, e.Bounds.Height - 16);
                }
            }

            string group = zh ? o.GroupZh : o.GroupEn;
            string name = zh ? o.NameZh : o.NameEn;
            string desc = zh ? o.DescZh : o.DescEn;
            string status = OptionStatus(o);
            Color nameColor = Theme.Text;
            Color groupColor = sel ? Theme.Alpha(190) : Theme.Alpha(132);
            Color descColor = sel ? Theme.Alpha(205) : Theme.Alpha(160);

            int statusWidth = string.IsNullOrEmpty(status) ? 0 :
                TextRenderer.MeasureText(status, descFont, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            int x = e.Bounds.X + 14;
            int right = e.Bounds.Right - 14 - statusWidth;
            int groupWidth = TextRenderer.MeasureText(group, groupFont, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

            TextRenderer.DrawText(e.Graphics, group, groupFont,
                new Rectangle(x, e.Bounds.Y + 7, groupWidth + 2, 18), groupColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, name, list.Font,
                new Rectangle(x + groupWidth + 10, e.Bounds.Y + 6,
                    Math.Max(20, right - (x + groupWidth + 10)), 20),
                nameColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, desc, descFont,
                new Rectangle(x, e.Bounds.Y + 28, Math.Max(20, right - x), 18), descColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            if (!string.IsNullOrEmpty(status))
            {
                TextRenderer.DrawText(e.Graphics, status, descFont,
                    new Rectangle(e.Bounds.Right - 14 - statusWidth, e.Bounds.Y + 7, statusWidth, 18),
                    groupColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private string OptionStatus(InstallerOption o)
        {
            if (o == null) return "";
            if (o.Id == "adb-auto") return L("内置就绪", "Built-in ready");
            if (o.Id == "adb-yyb")
            {
                for (int i = 0; i < devices.Count; i++)
                    if (AdbTool.MatchesProfile(o.Id, devices[i])) return L("已连接", "Connected");
                return L("已安装", "Installed");
            }
            if (o.Kind == InstallerKind.ApkStart) return L("已检测到", "Detected");
            if (o.Kind == InstallerKind.DragDrop) return L("可用", "Available");
            if (o.Kind == InstallerKind.DeviceApp) return L("已安装", "Installed");
            return L("已连接", "Connected");
        }

        private InstallerOption Current
        {
            get
            {
                if (list == null || list.SelectedIndex < 0 || list.SelectedIndex >= options.Count)
                    return null;
                return options[list.SelectedIndex];
            }
        }

        private void UpdateGetButton()
        {
            if (getBtn == null) return;
            InstallerOption o = Current;
            getBtn.Enabled = o != null && !string.IsNullOrEmpty(o.Url);
        }

        private void OpenSelectedUrl()
        {
            InstallerOption o = Current;
            if (o == null || string.IsNullOrEmpty(o.Url)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(o.Url);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void AcceptSelection()
        {
            InstallerOption o = Current;
            if (o == null) return;
            Selected = o;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogChrome.Apply(this, list);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (groupFont != null) groupFont.Dispose();
                if (descFont != null) descFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class SearchDialog : Form
    {
        private readonly bool zh;
        private readonly string initialQuery;
        private FieldPanel queryBox;
        private NeonButton searchBtn;
        private NeonButton versionsBtn;
        private NeonButton webBtn;
        private NeonButton closeBtn;
        private ListBox list;
        private Label status;
        private readonly List<SearchHit> hits = new List<SearchHit>();
        private bool searching;
        private int searchSeq;
        private Font avatarFont;
        private Font nameFont;
        private Font pkgFont;

        public string SelectedPackage;
        public string SelectedName;

        public SearchDialog(string query, bool zh)
        {
            this.zh = zh;
            this.initialQuery = query ?? "";
            Build();
        }

        private string L(string a, string b)
        {
            return zh ? a : b;
        }

        private void Build()
        {
            Text = L("搜索应用", "Search Apps");
            ClientSize = new Size(780, 548);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            DoubleBuffered = true;
            KeyPreview = true;
            avatarFont = Theme.Ui(11f, FontStyle.Bold);
            nameFont = Theme.Ui(10f, FontStyle.Bold);
            pkgFont = Theme.Ui(9f, FontStyle.Regular);

            LogoMark logo = new LogoMark();
            logo.Location = new Point(24, 20);
            logo.Size = new Size(40, 40);
            logo.Radius = 4;

            Label title = new Label();
            title.Text = L("搜索应用", "SEARCH APPS");
            title.Font = Theme.Ui(18f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.AutoSize = true;
            title.Location = new Point(76, 14);

            Label sub = new Label();
            sub.Text = L("输入应用名称，搜索后选择版本下载（最新版优先国内源）",
                         "Search by app name, pick a version; latest versions prefer China sources");
            sub.Font = Theme.Ui(9f, FontStyle.Regular);
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.Transparent;
            sub.AutoSize = true;
            sub.Location = new Point(78, 48);

            queryBox = new FieldPanel(L("应用名称，如 微信 / WeChat", "App name, e.g. WeChat"), 540, 40);
            queryBox.Radius = 4;
            queryBox.Location = new Point(26, 88);
            queryBox.SetLeadingIcon(1);
            queryBox.Value = initialQuery;
            Shared.OnEnterKey(queryBox.Input, DoSearch);

            searchBtn = new NeonButton();
            searchBtn.Kind = BtnKind.Primary;
            searchBtn.Text = L("搜索", "Search");
            searchBtn.IconKind = 7;
            searchBtn.Font = Theme.Ui(10.5f, FontStyle.Bold);
            searchBtn.Size = new Size(120, 40);
            searchBtn.Radius = 4;
            searchBtn.BackColor = Color.Transparent;
            searchBtn.Location = new Point(578, 88);
            searchBtn.Click += delegate { DoSearch(); };

            RoundedPanel card = new RoundedPanel();
            card.Size = new Size(728, 300);
            card.Location = new Point(26, 144);
            card.Radius = 6;
            card.FillColor = Theme.Surface;
            card.StrokeColor = Theme.Alpha(46);

            list = new BufferedListBox();
            list.Location = new Point(14, 14);
            list.Size = new Size(700, 272);
            list.BackColor = Theme.Surface;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = Theme.Ui(10f, FontStyle.Regular);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 52;
            list.IntegralHeight = false;
            list.DrawItem += DrawHit;
            list.DoubleClick += delegate { AcceptSelection(); };
            Shared.OnEnterKey(list, AcceptSelection);
            list.SelectedIndexChanged += delegate { versionsBtn.Enabled = list.SelectedIndex >= 0; };
            card.Controls.Add(list);

            status = new Label();
            status.Text = L("输入名称后点击搜索", "Type a name and search");
            status.AutoSize = false;
            status.Size = new Size(500, 22);
            status.ForeColor = Theme.Muted;
            status.BackColor = Color.Transparent;
            status.Font = Theme.Ui(9f, FontStyle.Regular);
            status.Location = new Point(26, 456);

            webBtn = new NeonButton();
            webBtn.Kind = BtnKind.Ghost;
            webBtn.Text = L("网页搜索 APKPure", "Search on APKPure web");
            webBtn.Font = Theme.Ui(9.5f, FontStyle.Regular);
            webBtn.Size = new Size(200, 38);
            webBtn.BackColor = Color.Transparent;
            webBtn.Location = new Point(26, 490);
            webBtn.Click += delegate { OpenWebSearch(); };

            closeBtn = new NeonButton();
            closeBtn.Kind = BtnKind.Secondary;
            closeBtn.Text = L("关闭", "Close");
            closeBtn.Font = Theme.Ui(9.5f, FontStyle.Regular);
            closeBtn.Size = new Size(96, 38);
            closeBtn.BackColor = Color.Transparent;
            closeBtn.Location = new Point(556, 490);
            closeBtn.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            versionsBtn = new NeonButton();
            versionsBtn.Kind = BtnKind.Primary;
            versionsBtn.Text = L("查看版本", "Versions");
            versionsBtn.Font = Theme.Ui(9.5f, FontStyle.Bold);
            versionsBtn.Size = new Size(110, 38);
            versionsBtn.BackColor = Color.Transparent;
            versionsBtn.Location = new Point(662, 490);
            versionsBtn.Enabled = false;
            versionsBtn.Click += delegate { AcceptSelection(); };

            Controls.Add(logo);
            Controls.Add(title);
            Controls.Add(sub);
            Controls.Add(queryBox);
            Controls.Add(searchBtn);
            Controls.Add(card);
            Controls.Add(status);
            Controls.Add(webBtn);
            Controls.Add(closeBtn);
            Controls.Add(versionsBtn);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            queryBox.Input.Focus();
            if (initialQuery.Length > 0) DoSearch();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogChrome.Apply(this, list);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            GlassBackdrop.Paint(e.Graphics, ClientRectangle);
        }

        private sealed class SearchTaskResult
        {
            public List<SearchHit> Hits;
            public string Error;
            public int Seq;
        }

        private void DoSearch()
        {
            string q = queryBox.Value.Trim();
            if (q.Length == 0 || searching) return;

            searching = true;
            searchBtn.Enabled = false;
            versionsBtn.Enabled = false;
            int seq = ++searchSeq;
            hits.Clear();
            FillList();
            SetStatus(L("搜索中…", "Searching…"), Theme.Amber);

            Task.Factory.StartNew(delegate
            {
                SearchTaskResult r = new SearchTaskResult();
                r.Seq = seq;
                try
                {
                    r.Hits = AppSearch.Search(q, zh, delegate(List<SearchHit> partial)
                    {
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (!IsDisposed && seq == searchSeq) ShowPartial(partial);
                            }));
                        }
                        catch { }
                    });
                }
                catch (Exception ex) { r.Error = ex.Message; }
                return r;
            }).ContinueWith(delegate(Task<SearchTaskResult> t)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(delegate { OnSearchDone(t.Result); }));
                }
                catch { }
            });
        }

        private void ShowPartial(List<SearchHit> partial)
        {
            if (IsDisposed) return;
            hits.Clear();
            if (partial != null) hits.AddRange(partial);
            FillList();
            versionsBtn.Enabled = hits.Count > 0;
            if (hits.Count > 0)
            {
                SetStatus(L("已找到 " + hits.Count + " 个，正在补充…",
                            "Found " + hits.Count + " so far, merging…"), Theme.Amber);
            }
        }

        private void FillList()
        {
            if (list == null) return;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                for (int i = 0; i < hits.Count; i++) list.Items.Add(hits[i]);
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            }
            finally { list.EndUpdate(); }
        }

        private void OnSearchDone(SearchTaskResult r)
        {
            if (IsDisposed || r.Seq != searchSeq) return;
            searching = false;
            searchBtn.Enabled = true;

            if (r.Error != null && (r.Hits == null || r.Hits.Count == 0))
            {
                SetStatus(L("搜索失败：", "Search failed: ") + Shared.Shorten(r.Error, 90), Theme.Red);
                return;
            }
            hits.Clear();
            if (r.Hits != null)
            {
                for (int i = 0; i < r.Hits.Count; i++) hits.Add(r.Hits[i]);
            }
            FillList();

            if (hits.Count == 0)
            {
                SetStatus(L("未找到结果。试试英文名，或使用网页搜索。",
                            "No results. Try an English name or use web search."), Theme.Amber);
                return;
            }
            list.Focus();
            versionsBtn.Enabled = true;
            SetStatus(L("找到 " + hits.Count + " 个结果，双击选择",
                        "Found " + hits.Count + " results, double-click to pick"), Theme.Green);
        }

        private void SetStatus(string text, Color color)
        {
            status.Text = text;
            status.ForeColor = color;
            status.Invalidate();
        }

        private void DrawHit(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= hits.Count) return;
            SearchHit hit = hits[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Rectangle r = e.Bounds;

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(selected
                ? Theme.Alpha(30)
                : Theme.Surface))
            {
                e.Graphics.FillRectangle(b, r);
            }
            if (selected)
            {
                using (SolidBrush acc = new SolidBrush(Theme.AccentA))
                    e.Graphics.FillRectangle(acc, r.X, r.Y, 3, r.Height);
            }

            Rectangle avatar = new Rectangle(r.X + 14, r.Y + 11, 30, 30);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(avatar);
                using (LinearGradientBrush grad = new LinearGradientBrush(
                    avatar, Theme.AccentA, Theme.AccentB, 45f))
                {
                    e.Graphics.FillPath(grad, p);
                }
            }
            string initial = string.IsNullOrEmpty(hit.Name) ? "?" : hit.Name.Substring(0, 1).ToUpperInvariant();
            TextRenderer.DrawText(e.Graphics, initial, avatarFont, avatar,
                Theme.Surface,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(e.Graphics, hit.Name, nameFont,
                new Rectangle(r.X + 54, r.Y + 8, r.Width - 70, 20), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(e.Graphics, hit.Package, pkgFont,
                new Rectangle(r.X + 54, r.Y + 28, r.Width - 70, 18), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        private void AcceptSelection()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= hits.Count) return;
            SelectedPackage = hits[list.SelectedIndex].Package;
            SelectedName = hits[list.SelectedIndex].Name;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void OpenWebSearch()
        {
            string q = queryBox.Value.Trim();
            if (q.Length == 0) return;
            string url = (zh ? "https://apkpure.com/cn/search?q=" : "https://apkpure.com/search?q=") +
                         Uri.EscapeDataString(q);
            try { Process.Start(url); }
            catch (Exception ex)
            {
                MessageBox.Show(this, L("无法打开浏览器：", "Cannot open browser: ") + ex.Message,
                    L("搜索应用", "Search Apps"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal sealed class VersionDialog : Form
    {
        private readonly string apkeepPath;
        private readonly string package;
        private readonly string appName;
        private readonly string sourceKey;
        private readonly bool zh;
        private ListBox list;
        private Label placeholder;
        private Label status;
        private NeonButton downloadBtn;
        private NeonButton cancelBtn;
        private NeonButton retryBtn;
        private bool loading;
        private YybInfo yybInfo;
        private WandoujiaInfo wandoujiaInfo;
        private FdroidInfo fdroidInfo;
        private AptoideInfo aptoideInfo;
        private CustomSourceInfo customInfo;
        private string customSourceName = "";
        private Font verFont;
        private Font verBoldFont;

        public string SelectedVersion = "";
        public string DirectUrl = "";
        public long DirectSize;
        public string DirectName = "";
        public string DirectSource = "应用宝";

        public VersionDialog(string apkeepPath, string package, string appName, string sourceKey, bool zh)
        {
            this.apkeepPath = apkeepPath;
            this.package = package;
            this.appName = string.IsNullOrEmpty(appName) ? package : appName;
            this.sourceKey = sourceKey;
            this.zh = zh;
            Build();
        }

        private string L(string a, string b)
        {
            return zh ? a : b;
        }

        private string SourceLabel()
        {
            return Shared.SourceLabel(sourceKey);
        }

        private void Build()
        {
            Text = L("选择版本", "Choose Version");
            ClientSize = new Size(640, 552);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            DoubleBuffered = true;
            KeyPreview = true;
            verFont = Theme.Ui(10f, FontStyle.Regular);
            verBoldFont = Theme.Ui(10f, FontStyle.Bold);

            LogoMark logo = new LogoMark();
            logo.Location = new Point(24, 20);
            logo.Size = new Size(40, 40);
            logo.Radius = 4;

            Label title = new Label();
            title.Text = L("选择版本", "CHOOSE VERSION");
            title.Font = Theme.Ui(18f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.AutoSize = true;
            title.Location = new Point(76, 14);

            Label sub = new Label();
            sub.Text = (appName == package) ? package : appName + "  ·  " + package;
            sub.Font = Theme.Ui(9f, FontStyle.Regular);
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.Transparent;
            sub.AutoEllipsis = true;
            sub.AutoSize = false;
            sub.Size = new Size(574, 22);
            sub.Location = new Point(78, 48);

            RoundedPanel card = new RoundedPanel();
            card.Size = new Size(588, 330);
            card.Location = new Point(26, 96);
            card.Radius = 6;
            card.FillColor = Theme.Surface;
            card.StrokeColor = Theme.Alpha(46);

            list = new BufferedListBox();
            list.Location = new Point(14, 14);
            list.Size = new Size(560, 302);
            list.BackColor = Theme.Surface;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = Theme.Ui(10f, FontStyle.Regular);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 36;
            list.IntegralHeight = false;
            list.DrawItem += DrawVersion;
            list.DoubleClick += delegate { Accept(); };
            Shared.OnEnterKey(list, Accept);
            list.SelectedIndexChanged += delegate { downloadBtn.Enabled = list.SelectedIndex >= 0; };
            card.Controls.Add(list);

            placeholder = new Label();
            placeholder.AutoSize = false;
            placeholder.Size = new Size(526, 150);
            placeholder.Location = new Point(31, 90);
            placeholder.TextAlign = ContentAlignment.MiddleCenter;
            placeholder.BackColor = Theme.Surface;
            placeholder.ForeColor = Theme.Muted;
            placeholder.Font = Theme.Ui(10f, FontStyle.Regular);
            placeholder.Visible = false;
            card.Controls.Add(placeholder);
            placeholder.BringToFront();

            status = new Label();
            status.Text = L("正在从 " + SourceLabel() + " 获取版本…", "Fetching versions from " + SourceLabel() + "…");
            status.AutoSize = false;
            status.Size = new Size(574, 40);
            status.ForeColor = Theme.Amber;
            status.BackColor = Color.Transparent;
            status.Font = Theme.Ui(9f, FontStyle.Regular);
            status.Location = new Point(26, 436);

            retryBtn = new NeonButton();
            retryBtn.Kind = BtnKind.Ghost;
            retryBtn.Text = L("重试", "Retry");
            retryBtn.Font = Theme.Ui(9.5f, FontStyle.Regular);
            retryBtn.Size = new Size(96, 38);
            retryBtn.BackColor = Color.Transparent;
            retryBtn.Location = new Point(26, 488);
            retryBtn.Enabled = false;
            retryBtn.Click += delegate { LoadVersions(); };

            cancelBtn = new NeonButton();
            cancelBtn.Kind = BtnKind.Secondary;
            cancelBtn.Text = L("取消", "Cancel");
            cancelBtn.Font = Theme.Ui(9.5f, FontStyle.Regular);
            cancelBtn.Size = new Size(96, 38);
            cancelBtn.BackColor = Color.Transparent;
            cancelBtn.Location = new Point(390, 488);
            cancelBtn.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            downloadBtn = new NeonButton();
            downloadBtn.Kind = BtnKind.Primary;
            downloadBtn.Text = L("下载此版本", "Download");
            downloadBtn.Font = Theme.Ui(9.5f, FontStyle.Bold);
            downloadBtn.Size = new Size(118, 38);
            downloadBtn.BackColor = Color.Transparent;
            downloadBtn.Location = new Point(496, 488);
            downloadBtn.Enabled = false;
            downloadBtn.Click += delegate { Accept(); };

            Controls.Add(logo);
            Controls.Add(title);
            Controls.Add(sub);
            Controls.Add(card);
            Controls.Add(status);
            Controls.Add(retryBtn);
            Controls.Add(cancelBtn);
            Controls.Add(downloadBtn);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LoadVersions();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogChrome.Apply(this, list);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            GlassBackdrop.Paint(e.Graphics, ClientRectangle);
        }

        private sealed class VersionsLoadResult
        {
            public VersionFetchResult Apk;
            public YybInfo Yyb;
            public WandoujiaInfo Wandoujia;
            public FdroidInfo Fdroid;
            public AptoideInfo Aptoide;
            public CustomSourceInfo Custom;
            public string CustomName = "";
        }

        private void LoadVersions()
        {
            if (loading) return;
            loading = true;
            yybInfo = null;
            wandoujiaInfo = null;
            fdroidInfo = null;
            aptoideInfo = null;
            customInfo = null;
            customSourceName = "";
            DirectUrl = "";
            DirectSource = "应用宝";
            downloadBtn.Enabled = false;
            retryBtn.Enabled = false;
            status.ForeColor = Theme.Amber;
            status.Text = L("正在从 " + SourceLabel() + " 获取版本…",
                            "Fetching versions from " + SourceLabel() + "…");
            list.Items.Clear();
            SetPlaceholder(L("正在获取版本…\n请稍候", "Fetching versions…\nPlease wait"), Theme.Muted);

            Task.Factory.StartNew(delegate
            {
                VersionsLoadResult vr = new VersionsLoadResult();
                vr.Apk = ApkVersions.Fetch(apkeepPath, package, sourceKey);
                if (vr.Apk.Versions.Count == 0 && ShouldRetryVersions(vr.Apk))
                {
                    System.Threading.Thread.Sleep(450);
                    vr.Apk = ApkVersions.Fetch(apkeepPath, package, sourceKey);
                }
                if (vr.Apk.Versions.Count == 0)
                {
                    // 先试用户自己加的来源
                    List<CustomSource> customs = CustomSources.Load();
                    for (int i = 0; i < customs.Count; i++)
                    {
                        try
                        {
                            CustomSourceInfo info = CustomSources.Fetch(customs[i], package, "");
                            if (info.Ok)
                            {
                                vr.Custom = info;
                                vr.CustomName = customs[i].Name;
                                break;
                            }
                        }
                        catch { }
                    }
                }

                if (vr.Apk.Versions.Count == 0 && vr.Custom != null)
                {
                    // 用户自建源优先，不再额外请求
                }
                else
                {
                    // APKPure 负责历史版本；最新版优先交给国内源 / 开源仓库
                    FetchDomesticLatest(vr);
                    bool domestic = (vr.Yyb != null && vr.Yyb.Ok) ||
                                    (vr.Wandoujia != null && vr.Wandoujia.Ok) ||
                                    (vr.Fdroid != null && vr.Fdroid.Ok);
                    if (vr.Apk.Versions.Count == 0 && !domestic)
                    {
                        try { vr.Aptoide = AptoideSource.Fetch(package); }
                        catch { }
                    }
                }
                return vr;
            }).ContinueWith(delegate(Task<VersionsLoadResult> t)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(delegate { OnVersionsLoaded(t.Result); }));
                }
                catch { }
            });
        }

        /// <summary>按 应用宝 → 豌豆荚 → F-Droid 的顺序取最新版；谁先成功用谁。</summary>
        private void FetchDomesticLatest(VersionsLoadResult vr)
        {
            try { vr.Yyb = YybSource.Fetch(package); }
            catch { }
            if (vr.Yyb != null && vr.Yyb.Ok) return;

            try { vr.Wandoujia = WandoujiaSource.Fetch(package); }
            catch { }
            if (vr.Wandoujia != null && vr.Wandoujia.Ok) return;

            try { vr.Fdroid = FdroidSource.Fetch(package); }
            catch { }
        }

        private static bool ShouldRetryVersions(VersionFetchResult r)
        {
            if (r == null || r.Error == null) return false;
            if (r.Error == "No versions available on this source.") return false;
            if (r.Error.IndexOf("Timed out", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        private void SetPlaceholder(string text, Color color)
        {
            if (placeholder == null) return;
            placeholder.Text = text ?? "";
            placeholder.ForeColor = color;
            placeholder.Visible = !string.IsNullOrEmpty(text);
            if (placeholder.Visible) placeholder.BringToFront();
        }

        private void ShowSingleVersion(string version, string statusText)
        {
            SetPlaceholder(null, Theme.Muted);
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                list.Items.Add(version.Length > 0 ? version : L("最新版", "Latest"));
                list.SelectedIndex = 0;
            }
            finally { list.EndUpdate(); }
            list.Focus();
            downloadBtn.Enabled = true;
            status.ForeColor = Theme.Green;
            status.Text = statusText;
        }

        private void OnVersionsLoaded(VersionsLoadResult res)
        {
            if (IsDisposed) return;
            loading = false;
            retryBtn.Enabled = true;

            VersionFetchResult r = res.Apk;
            yybInfo = res.Yyb;
            wandoujiaInfo = res.Wandoujia;
            fdroidInfo = res.Fdroid;

            if (r.Versions.Count == 0 && res.Custom != null && res.Custom.Ok)
            {
                customInfo = res.Custom;
                customSourceName = res.CustomName;
                string latest = customInfo.Version.Length > 0 ? customInfo.Version : "latest";
                ShowSingleVersion(customInfo.Version,
                    L(SourceLabel() + " 未收录，已改用自定义源「" + res.CustomName + "」（最新版 " + latest + "）。",
                      "Not available on " + SourceLabel() + "; using custom source \"" +
                      res.CustomName + "\", latest " + latest + " only."));
                return;
            }

            if (r.Versions.Count == 0 && res.Yyb != null && res.Yyb.Ok)
            {
                yybInfo = res.Yyb;
                string latest = yybInfo.Version.Length > 0 ? yybInfo.Version : "latest";
                ShowSingleVersion(yybInfo.Version,
                    L(SourceLabel() + " 未收录，已自动改用应用宝源（仅提供最新版 " + latest + "）。",
                      "Not available on " + SourceLabel() + "; using Tencent MyApp, latest " +
                      latest + " only."));
                return;
            }

            if (r.Versions.Count == 0 && res.Wandoujia != null && res.Wandoujia.Ok)
            {
                wandoujiaInfo = res.Wandoujia;
                string latest = wandoujiaInfo.Version.Length > 0 ? wandoujiaInfo.Version : "latest";
                ShowSingleVersion(wandoujiaInfo.Version,
                    L(SourceLabel() + " / 应用宝未收录，已改用豌豆荚（国内源，最新版 " + latest + "）。",
                      "Not available on " + SourceLabel() + " or MyApp; using Wandoujia, latest " +
                      latest + " only."));
                return;
            }

            if (r.Versions.Count == 0 && res.Fdroid != null && res.Fdroid.Ok)
            {
                fdroidInfo = res.Fdroid;
                string latest = fdroidInfo.Version.Length > 0 ? fdroidInfo.Version : "latest";
                ShowSingleVersion(fdroidInfo.Version,
                    L(SourceLabel() + " / 应用宝 / 豌豆荚未收录，已改用 F-Droid 开源仓库（清华镜像，最新版 " + latest + "）。",
                      "Not available on " + SourceLabel() + ", MyApp or Wandoujia; using F-Droid " +
                      "open-source repo (TUNA mirror), latest " + latest + " only."));
                return;
            }

            if (r.Versions.Count == 0 && res.Aptoide != null && res.Aptoide.Ok)
            {
                aptoideInfo = res.Aptoide;
                string latest = aptoideInfo.Version.Length > 0 ? aptoideInfo.Version : "latest";
                ShowSingleVersion(aptoideInfo.Version,
                    L(SourceLabel() + " / 应用宝 / 豌豆荚 / F-Droid 均未收录，已改用 Aptoide（最新版 " + latest + "）。",
                      "Not available on " + SourceLabel() + ", MyApp, Wandoujia or F-Droid; using Aptoide, latest " +
                      latest + " only."));
                return;
            }

            if (r.Error != null || r.Versions.Count == 0)
            {
                string yybDetail = "";
                if (res.Yyb != null)
                {
                    if (res.Yyb.NotFound)
                        yybDetail = L("应用宝也未收录该应用。", "Not available on Tencent MyApp either.");
                    else if (res.Yyb.Error.Length > 0)
                        yybDetail = L("应用宝查询失败：", "Tencent MyApp failed: ") + Shared.Shorten(res.Yyb.Error, 110);
                }

                string head;
                string hint;
                string detail;

                if (r.Error == "No versions available on this source.")
                {
                    head = L(SourceLabel() + " 未收录该应用", "Not available on " + SourceLabel());
                    hint = L("没有可用版本，无法通过 " + SourceLabel() + " 下载。",
                             "No versions found on " + SourceLabel() + ".");
                    detail = yybDetail.Length > 0
                        ? yybDetail
                        : L("提示：部分国内应用未上架 APKPure，可返回搜索窗口换一个应用试试。",
                            "Tip: some apps are not published on APKPure. Try another app from search.");
                }
                else if (r.Error == null)
                {
                    head = L("未找到可用版本", "No versions found");
                    hint = L("请点击「重试」，或换一个应用。", "Click Retry or pick another app.");
                    detail = yybDetail;
                }
                else if (r.Error.IndexOf("Timed out", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    head = L("获取版本超时", "Request timed out");
                    hint = L("网络较慢或服务器无响应。", "Network is slow or the server is not responding.");
                    detail = yybDetail.Length > 0 ? yybDetail : L("请点击「重试」。", "Please click Retry.");
                }
                else
                {
                    head = L("获取版本失败", "Failed to fetch versions");
                    hint = L("可能是网络或服务器临时故障。", "Temporary network or server problem.");
                    detail = (yybDetail.Length > 0 ? yybDetail + "  " : "") +
                             L("详情：", "Details: ") + Shared.Shorten(r.Error, 130);
                }

                SetPlaceholder(head + "\n\n" + hint, Theme.Red);
                status.ForeColor = Theme.Red;
                status.Text = detail;
                downloadBtn.Enabled = false;
                return;
            }

            SetPlaceholder(null, Theme.Muted);
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                list.Items.Add(L("最新版（Latest）", "Latest version"));
                for (int i = 0; i < r.Versions.Count; i++) list.Items.Add(r.Versions[i]);
                list.SelectedIndex = 0;
            }
            finally { list.EndUpdate(); }
            list.Focus();
            downloadBtn.Enabled = true;
            status.ForeColor = Theme.Green;
            string cnName = "";
            string cnNameEn = "";
            if (yybInfo != null && yybInfo.Ok) { cnName = "应用宝"; cnNameEn = "Tencent MyApp"; }
            else if (wandoujiaInfo != null && wandoujiaInfo.Ok) { cnName = "豌豆荚"; cnNameEn = "Wandoujia"; }
            else if (fdroidInfo != null && fdroidInfo.Ok) { cnName = "F-Droid 清华镜像"; cnNameEn = "F-Droid TUNA mirror"; }
            status.Text = cnName.Length > 0
                ? L("共 " + r.Versions.Count + " 个版本；最新版优先走" + cnName + "，具体版本走 APKPure。",
                    r.Versions.Count + " versions available; latest via " + cnNameEn +
                    ", specific versions via APKPure.")
                : L("共 " + r.Versions.Count + " 个版本，选择后点击下载。",
                    r.Versions.Count + " versions available. Pick one and download.");
        }

        private void DrawVersion(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Rectangle r = e.Bounds;
            using (SolidBrush b = new SolidBrush(selected
                ? Theme.Alpha(30)
                : Theme.Surface))
            {
                e.Graphics.FillRectangle(b, r);
            }
            if (selected)
            {
                using (SolidBrush acc = new SolidBrush(Theme.AccentA))
                    e.Graphics.FillRectangle(acc, r.X, r.Y, 3, r.Height);
            }
            string text = Convert.ToString(list.Items[e.Index]);
            Color color = e.Index == 0 ? Theme.AccentA : Theme.Text;
            TextRenderer.DrawText(e.Graphics, text, e.Index == 0 ? verBoldFont : verFont,
                new Rectangle(r.X + 16, r.Y, r.Width - 32, r.Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                TextFormatFlags.EndEllipsis);
        }

        private bool AcceptLatestDomestic()
        {
            if (yybInfo != null && yybInfo.Ok)
            {
                SelectedVersion = yybInfo.Version;
                DirectUrl = yybInfo.Url;
                DirectSize = yybInfo.Size;
                DirectName = yybInfo.Name;
                DirectSource = L("应用宝", "Tencent MyApp");
                return true;
            }
            if (wandoujiaInfo != null && wandoujiaInfo.Ok)
            {
                SelectedVersion = wandoujiaInfo.Version;
                DirectUrl = wandoujiaInfo.Url;
                DirectSize = wandoujiaInfo.Size;
                DirectName = wandoujiaInfo.Name;
                DirectSource = L("豌豆荚", "Wandoujia");
                return true;
            }
            if (fdroidInfo != null && fdroidInfo.Ok)
            {
                SelectedVersion = fdroidInfo.Version;
                DirectUrl = fdroidInfo.Url;
                DirectSize = fdroidInfo.Size;
                DirectName = fdroidInfo.Name;
                DirectSource = L("F-Droid（清华镜像）", "F-Droid (TUNA mirror)");
                return true;
            }
            return false;
        }

        private void Accept()
        {
            if (list.SelectedIndex < 0) return;
            if (customInfo != null && customInfo.Ok)
            {
                SelectedVersion = customInfo.Version;
                DirectUrl = customInfo.Url;
                DirectSize = customInfo.Size;
                DirectName = customInfo.Name;
                DirectSource = customSourceName.Length > 0 ? customSourceName : customInfo.Name;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            // 选「最新版」时优先国内源 / F-Droid；选具体版本时仍走 APKPure
            if (list.SelectedIndex == 0 && AcceptLatestDomestic())
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            if (aptoideInfo != null && aptoideInfo.Ok)
            {
                SelectedVersion = aptoideInfo.Version;
                DirectUrl = aptoideInfo.Url;
                DirectSize = aptoideInfo.Size;
                DirectName = aptoideInfo.Name;
                DirectSource = "Aptoide";
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            SelectedVersion = list.SelectedIndex <= 0 ? "" : Convert.ToString(list.Items[list.SelectedIndex]);
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class DownloadJob
    {
        public bool IsDirect;
        public string AppId = "";
        public string Version = "";
        public string Source = "";
        public string OutDir = "";
        public string AppName = "";
        public string Url = "";
        public long Size;
        public string SourceLabel = "";
        // 自动重试与换源的状态位
        public int Retries;
        public bool TriedMyApp;
        public bool TriedWandoujia;
        public bool TriedFdroid;
        public bool TriedAptoide;
        public int CustomIndex;
    }

    internal sealed class MainForm : Form
    {

        private FieldPanel pkgField;
        private FieldPanel outField;
        private NeonButton browseBtn;
        private NeonButton searchBtn;
        private NeonButton sourceBtn;
        private NeonButton startBtn;
        private NeonButton listBtn;
        private NeonButton stopBtn;
        private NeonButton openBtn;
        private NeonButton installBtn;
        private NeonButton clearBtn;
        private NeonButton copyBtn;
        private Label versionLabel;
        private Label queueLabel;
        private MarqueeBar bar;
        private RichTextBox logBox;
        private Label logPlaceholder;
        private RoundedPanel consolePanel;
        private GlassPanel consolePad;
        private Label statusLabel;
        private Label statusDot;
        private RoundedPanel statusPill;
        private HeaderPanel headerPanel;
        private Label titleApk;
        private Label titleCn;
        private GradientBar titleSep;
        private Label headerSubtitle;
        private Label coreLabel;
        private Label kicker;
        private Label metaA;
        private Label metaB;
        private Label srcMeta;
        private SectionHead targetHead;
        private SectionHead logHead;
        private Label outputTag;
        private Label logLive;
        private Timer liveTimer;
        private string pendingVersion = "";
        private Label noteLabel;
        private NeonButton langBtn;
        private NeonButton themeBtn;
        private ChromeButton chromeMax;
        private bool zhLang = true;
        private string statusZhText = "就绪";
        private string statusEnText = "Ready";
        private int statusKind;
        private readonly List<LogLine> logLines = new List<LogLine>();

        private enum LogTone
        {
            Normal,
            Muted,
            Green,
            Amber,
            Red
        }

        private sealed class LogLine
        {
            public string Stamp;
            public string Text;
            public LogTone Tone;
        }

        private string apkeepPath;
        private Process current;
        private System.Threading.CancellationTokenSource directCts;
        private bool running;
        private bool stopRequested;
        private DateTime lastStart;
        private readonly Queue<DownloadJob> jobQueue = new Queue<DownloadJob>();
        private DownloadJob activeJob;
        private Timer apkProgressTimer;
        private string apkProgressDir = "";
        private DateTime apkProgressSince;
        private long apkProgressLastBytes;
        private DateTime apkProgressLastTick;
        private bool apkProgressDeterminate;
        private bool installing;
        private string lastApkPath = "";
        private string lastApkPackage = "";

        public MainForm()
        {
            LoadTheme();
            LoadLanguage();
            BuildUi();
            ApplyTheme();
            RefreshSourceMeta();

            try { AppSearch.Warmup(); }
            catch { }

            try
            {
                apkeepPath = Program.EnsureApkeep();
                AppendLog(L("内置程序 · apkeep 1.1.0：已加载",
                            "Embedded component · apkeep 1.1.0: loaded"), Theme.Green);
            }
            catch (Exception ex)
            {
                apkeepPath = null;
                startBtn.Enabled = false;
                listBtn.Enabled = false;
                AppendLog(L("内置程序 · apkeep：加载失败 · ",
                            "Embedded component · apkeep: load failed · ") + ex.Message, Theme.Red);
                MessageBox.Show(this, L("初始化失败：", "Initialization failed: ") + ex.Message,
                    "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            CheckBuiltinComponents();
        }

        private void DetectRecentPackage()
        {
            if (!string.IsNullOrEmpty(lastApkPath) && File.Exists(lastApkPath)) return;
            try
            {
                string dir = outField == null ? "" : outField.Value.Trim();
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                DateTime cutoff = DateTime.Now.AddMinutes(-30);
                FileInfo[] files = new DirectoryInfo(dir).GetFiles();
                FileInfo latest = null;
                for (int i = 0; i < files.Length; i++)
                {
                    if (!Shared.IsPackageFile(files[i].Name)) continue;
                    if (files[i].LastWriteTime < cutoff) continue;
                    if (!Shared.IsValidArchive(files[i].FullName)) continue;
                    if (latest == null || files[i].LastWriteTime > latest.LastWriteTime)
                        latest = files[i];
                }
                if (latest == null) return;

                lastApkPath = latest.FullName;
                string name = Path.GetFileNameWithoutExtension(latest.Name);
                lastApkPackage = name.StartsWith("com.", StringComparison.OrdinalIgnoreCase) &&
                                  name.IndexOf(' ') < 0 ? name : "";
                if (installBtn != null) installBtn.Enabled = !installing;
                AppendLog(L("检测到最近下载的安装包：", "Recent package detected: ") +
                          latest.Name, Theme.Muted);
            }
            catch { }
        }

        private void CheckBuiltinComponents()
        {
            try
            {
                string adb = Program.EnsureBuiltinAdb();
                if (string.IsNullOrEmpty(adb))
                {
                    AppendLog(L("内置程序 · ADB：未加载（资源缺失或被安全软件拦截）",
                                "Embedded component · ADB: not loaded (missing resource or blocked)"), Theme.Amber);
                }
                else
                {
                    string version = AdbTool.Version(adb);
                    string first = (version ?? "").Split('\n')[0].Trim();
                    if (version.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase) || first.Length == 0)
                    {
                        AppendLog(L("内置程序 · ADB：文件已加载，但无法运行 · ",
                                    "Embedded component · ADB: extracted but cannot run · ") +
                                  Shared.Shorten(version, 120), Theme.Amber);
                    }
                    else
                    {
                        AppendLog(L("内置程序 · ADB：已加载 · ",
                                    "Embedded component · ADB: loaded · ") + first, Theme.Green);
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog(L("内置程序 · ADB：检查失败 · ",
                            "Embedded component · ADB: check failed · ") + ex.Message, Theme.Amber);
            }

            try
            {
                string apkStartExe = ApkStartTool.FindExecutable();
                bool installed = !string.IsNullOrEmpty(apkStartExe) || ApkStartTool.HasApkStartAssociation();
                AppendLog(installed
                    ? L("内置运行环境 · ApkStart：已检测到", "Embedded runtime · ApkStart: detected") +
                      (string.IsNullOrEmpty(apkStartExe) ? "" : " · " + apkStartExe)
                    : L("内置运行环境 · ApkStart：未安装（可在安装器里一键安装）",
                        "Embedded runtime · ApkStart: not installed (one-click install available)"),
                    installed ? Theme.Green : Theme.Muted);
            }
            catch (Exception ex)
            {
                AppendLog(L("内置运行环境 · ApkStart：检查失败 · ",
                            "Embedded runtime · ApkStart: check failed · ") + ex.Message, Theme.Amber);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            if (WindowState == FormWindowState.Normal)
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                Location = new Point(
                    wa.X + (wa.Width - Width) / 2,
                    wa.Y + (wa.Height - Height) / 2);
            }
            Opacity = 0;
            Timer fade = new Timer();
            fade.Interval = 15;
            fade.Tick += delegate
            {
                if (IsDisposed) { fade.Stop(); return; }
                Opacity = Math.Min(1.0, Opacity + 0.14);
                if (Opacity >= 1.0) { fade.Stop(); fade.Dispose(); }
            };
            fade.Start();
            pkgField.Input.Focus();
            DetectRecentPackage();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int pref = 2;
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref pref, 4);
                int border = 0x00000000;
                NativeMethods.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (Width < 200 || Height < 200) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(Width * 0.5f - 760f, -540f, 1520f, 960f);
                using (PathGradientBrush glow = new PathGradientBrush(path))
                {
                    glow.CenterColor = Theme.Alpha(8);
                    glow.SurroundColors = new Color[] { Theme.Alpha(0) };
                    g.FillPath(glow, path);
                }
            }
        }

        private void BuildUi()
        {
            SuspendLayout();

            Text = "APK Predator";
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(1200, 880);
            MinimumSize = new Size(1080, 760);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            Font = Theme.Ui(9.75f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;
            DoubleBuffered = true;
            Padding = new Padding(5);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            // ---------- 左侧仪表导轨 ----------
            SideRail rail = new SideRail();
            rail.Dock = DockStyle.Fill;

            LogoMark railLogo = new LogoMark();
            railLogo.Radius = 4;
            railLogo.Size = new Size(42, 42);
            railLogo.Location = new Point(17, 24);
            rail.Controls.Add(railLogo);

            // ---------- 顶部 ----------
            HeaderPanel header = new HeaderPanel();
            header.Dock = DockStyle.Fill;
            headerPanel = header;

            kicker = new Label();
            kicker.Text = "SECURE  ANDROID  ACQUISITION";
            kicker.ForeColor = Theme.Muted;
            kicker.BackColor = Color.Transparent;
            kicker.Font = new Font("Consolas", 8.75f, FontStyle.Bold);
            kicker.AutoSize = true;
            kicker.Location = new Point(52, 24);

            titleApk = new Label();
            titleApk.Text = "APK";
            titleApk.ForeColor = Theme.Text;
            titleApk.BackColor = Color.Transparent;
            titleApk.Font = new Font("Bahnschrift", 40f, FontStyle.Bold);
            titleApk.AutoSize = true;
            titleApk.Location = new Point(40, 26);

            titleSep = new GradientBar();
            titleSep.Radius = 1;
            titleSep.TopColor = Theme.Alpha(235);
            titleSep.BottomColor = Theme.Alpha(55);
            titleSep.Size = new Size(2, 36);
            titleSep.Location = new Point(140, 42);
            titleSep.BackColor = Color.Transparent;

            titleCn = new Label();
            titleCn.Text = "PREDATOR";
            titleCn.ForeColor = Theme.Text;
            titleCn.BackColor = Color.Transparent;
            titleCn.Font = Theme.Ui(34f, FontStyle.Bold);
            titleCn.AutoSize = true;
            titleCn.Location = new Point(160, 36);

            headerSubtitle = new Label();
            headerSubtitle.Text = "极速 APK 获取终端";
            headerSubtitle.ForeColor = Theme.Muted;
            headerSubtitle.Font = Theme.Ui(10.25f, FontStyle.Regular);
            headerSubtitle.AutoSize = true;
            headerSubtitle.BackColor = Color.Transparent;
            headerSubtitle.Location = new Point(42, 104);

            coreLabel = new Label();
            coreLabel.Text = "·   APKEEP CORE 1.1.0";
            coreLabel.ForeColor = Theme.Alpha(146);
            coreLabel.BackColor = Color.Transparent;
            coreLabel.Font = new Font("Consolas", 9f);
            coreLabel.AutoSize = true;
            coreLabel.Location = new Point(200, 107);

            metaA = new Label();
            metaA.Text = "APKPURE   ·   LATEST   ·   AUTO";
            metaA.ForeColor = Theme.Alpha(150);
            metaA.BackColor = Color.Transparent;
            metaA.Font = new Font("Consolas", 8.5f);
            metaA.AutoSize = true;

            metaB = new Label();
            metaB.Text = "SOURCE LOCKED  /  RISK AUTO-ACK";
            metaB.ForeColor = Theme.Alpha(108);
            metaB.BackColor = Color.Transparent;
            metaB.Font = new Font("Consolas", 8.5f);
            metaB.AutoSize = true;

            langBtn = new NeonButton();
            langBtn.Kind = BtnKind.Ghost;
            langBtn.Text = "EN";
            langBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            langBtn.Size = new Size(58, 30);
            langBtn.Radius = 3;
            langBtn.BackColor = Color.Transparent;
            langBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            langBtn.Click += delegate { ToggleLanguage(); };

            themeBtn = new NeonButton();
            themeBtn.Kind = BtnKind.Ghost;
            themeBtn.Text = "白底";
            themeBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            themeBtn.Size = new Size(66, 30);
            themeBtn.Radius = 3;
            themeBtn.BackColor = Color.Transparent;
            themeBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            themeBtn.Click += delegate { ToggleTheme(); };

            header.Controls.Add(kicker);
            header.Controls.Add(titleApk);
            header.Controls.Add(titleSep);
            header.Controls.Add(titleCn);
            header.Controls.Add(headerSubtitle);
            header.Controls.Add(coreLabel);
            header.Controls.Add(metaA);
            header.Controls.Add(metaB);
            header.Controls.Add(langBtn);
            header.Controls.Add(themeBtn);

            header.Resize += delegate
            {
                int w = header.ClientSize.Width;
                int inset = 40;
                int right = w - inset;
                header.ContentInset = inset;
                kicker.Left = inset + 12;
                titleApk.Left = inset;
                headerSubtitle.Left = inset + 2;
                LayoutHeaderTitle();
                langBtn.Location = new Point(right - langBtn.Width, 26);
                themeBtn.Location = new Point(langBtn.Left - 8 - themeBtn.Width, 26);
                metaA.Location = new Point(right - metaA.PreferredWidth, 92);
                metaB.Location = new Point(right - metaB.PreferredWidth, 110);
                header.Invalidate();
            };

            // ---------- 底部状态栏 ----------
            GlassPanel statusBar = new GlassPanel();
            statusBar.Dock = DockStyle.Fill;
            statusBar.BackColor = Color.Transparent;

            statusPill = new RoundedPanel();
            statusPill.Radius = 3;
            statusPill.FillColor = Theme.Alpha(10);
            statusPill.StrokeColor = Theme.Alpha(38);
            statusPill.Size = new Size(200, 22);
            statusPill.Location = new Point(40, 4);

            statusDot = new Label();
            statusDot.Text = "●";
            statusDot.ForeColor = Theme.AccentA;
            statusDot.AutoSize = true;
            statusDot.BackColor = Color.Transparent;
            statusDot.Font = Theme.Ui(8f, FontStyle.Regular);
            statusDot.Location = new Point(10, 4);

            statusLabel = new Label();
            statusLabel.Text = "就绪";
            statusLabel.AutoSize = true;
            statusLabel.ForeColor = Theme.Text;
            statusLabel.BackColor = Color.Transparent;
            statusLabel.Font = Theme.Ui(9f, FontStyle.Regular);
            statusLabel.Location = new Point(26, 3);

            srcMeta = new Label();
            srcMeta.Text = "CN FIRST  /  APKPURE  /  AUTO";
            srcMeta.AutoSize = true;
            srcMeta.ForeColor = Theme.Alpha(126);
            srcMeta.BackColor = Color.Transparent;
            srcMeta.Font = new Font("Consolas", 8.5f);
            srcMeta.Location = new Point(240, 7);

            queueLabel = new Label();
            queueLabel.Text = "";
            queueLabel.AutoSize = true;
            queueLabel.Visible = false;
            queueLabel.ForeColor = Theme.Alpha(155);
            queueLabel.BackColor = Color.Transparent;
            queueLabel.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
            queueLabel.Location = new Point(500, 7);

            noteLabel = new Label();
            noteLabel.Text = "第三方 APK 请自行核实安全性";
            noteLabel.AutoSize = true;
            noteLabel.ForeColor = Theme.Alpha(120);
            noteLabel.BackColor = Color.Transparent;
            noteLabel.Font = Theme.Ui(9f, FontStyle.Regular);
            noteLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            versionLabel = new Label();
            versionLabel.Text = "v8.0";
            versionLabel.ForeColor = Theme.Alpha(150);
            versionLabel.BackColor = Color.Transparent;
            versionLabel.Font = new Font("Consolas", 8.5f);
            versionLabel.AutoSize = true;
            versionLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            statusPill.Controls.Add(statusDot);
            statusPill.Controls.Add(statusLabel);
            statusBar.Controls.Add(statusPill);
            statusBar.Controls.Add(srcMeta);
            statusBar.Controls.Add(queueLabel);
            statusBar.Controls.Add(noteLabel);
            statusBar.Controls.Add(versionLabel);
            statusBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Alpha(30)))
                    e.Graphics.DrawLine(p, 0, 0, statusBar.Width, 0);
            };
            statusBar.Resize += delegate
            {
                int w = statusBar.ClientSize.Width;
                int inset = 40;
                statusPill.Left = inset;
                FitStatusPill();
                noteLabel.Location = new Point(w - inset - noteLabel.PreferredWidth, 6);
                versionLabel.Location = new Point(noteLabel.Left - versionLabel.PreferredWidth - 18, 6);
            };

            // ---------- 目标输入 ----------
            targetHead = new SectionHead();
            targetHead.Index = "01";
            targetHead.Caption = "目标应用";
            targetHead.RightInset = 190;
            targetHead.Hint = "ENTER 下载   /   ESC 停止";
            targetHead.Dock = DockStyle.Fill;

            GlassTable cmdRow = new GlassTable();
            cmdRow.Dock = DockStyle.Fill;
            cmdRow.ColumnCount = 7;
            cmdRow.RowCount = 1;
            cmdRow.BackColor = Color.Transparent;
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96f));
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88f));
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
            cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236f));
            cmdRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            pkgField = new FieldPanel("输入包名或应用名，例如 微信 / com.tencent.mm", 640, 64);
            pkgField.Radius = 4;
            pkgField.Dock = DockStyle.Fill;
            pkgField.Input.Font = Theme.Ui(12.5f, FontStyle.Regular);
            pkgField.SetLeadingIcon(4);
            pkgField.Input.KeyDown += FieldKeyDown;
            pkgField.Input.TextChanged += delegate { pendingVersion = ""; };

            searchBtn = new NeonButton();
            searchBtn.Kind = BtnKind.Secondary;
            searchBtn.Text = "搜索";
            searchBtn.IconKind = 7;
            searchBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            searchBtn.Radius = 4;
            searchBtn.BackColor = Color.Transparent;
            searchBtn.Dock = DockStyle.Fill;
            searchBtn.Margin = new Padding(0, 10, 0, 10);
            searchBtn.Click += delegate { SearchApps(); };

            sourceBtn = new NeonButton();
            sourceBtn.Kind = BtnKind.Secondary;
            sourceBtn.Text = "下载源";
            sourceBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            sourceBtn.Radius = 4;
            sourceBtn.BackColor = Color.Transparent;
            sourceBtn.Dock = DockStyle.Fill;
            sourceBtn.Margin = new Padding(0, 10, 0, 10);
            sourceBtn.Click += delegate { ManageSources(); };

            startBtn = new NeonButton();
            startBtn.Kind = BtnKind.Primary;
            startBtn.Text = "开始下载";
            startBtn.IconKind = 1;
            startBtn.Font = Theme.Ui(11.5f, FontStyle.Bold);
            startBtn.Radius = 4;
            startBtn.BackColor = Color.Transparent;
            startBtn.Dock = DockStyle.Fill;
            startBtn.Click += delegate { StartRun(); };

            cmdRow.Controls.Add(pkgField, 0, 0);
            cmdRow.Controls.Add(searchBtn, 2, 0);
            cmdRow.Controls.Add(sourceBtn, 4, 0);
            cmdRow.Controls.Add(startBtn, 6, 0);

            bar = new MarqueeBar();
            bar.Radius = 1;
            bar.Dock = DockStyle.Fill;
            bar.Margin = new Padding(0, 4, 0, 0);

            Hairline rule = new Hairline();
            rule.Dock = DockStyle.Fill;

            // ---------- 保存位置与操作 ----------
            outputTag = new Label();
            outputTag.Text = "02 / 保存位置";
            outputTag.ForeColor = Theme.Alpha(140);
            outputTag.BackColor = Color.Transparent;
            outputTag.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
            outputTag.AutoSize = true;
            outputTag.TextAlign = ContentAlignment.MiddleLeft;
            outputTag.Dock = DockStyle.Left;

            outField = new FieldPanel("选择 APK 保存位置", 306, 44);
            outField.Radius = 4;
            outField.Dock = DockStyle.Fill;
            outField.Margin = new Padding(0, 5, 0, 5);
            outField.SetLeadingIcon(3);
            outField.Input.KeyDown += FieldKeyDown;
            outField.Input.LostFocus += delegate { SaveOutDir(); };
            outField.Value = LoadOutDir();

            browseBtn = new NeonButton();
            browseBtn.Kind = BtnKind.Secondary;
            browseBtn.Text = "浏览";
            browseBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            browseBtn.Radius = 4;
            browseBtn.BackColor = Color.Transparent;
            browseBtn.Dock = DockStyle.Fill;
            browseBtn.Margin = new Padding(0, 9, 0, 9);
            browseBtn.Click += delegate { BrowseOutput(); };

            listBtn = new NeonButton();
            listBtn.Kind = BtnKind.Ghost;
            listBtn.Text = "版本列表";
            listBtn.IconKind = 2;
            listBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            listBtn.Radius = 4;
            listBtn.BackColor = Color.Transparent;
            listBtn.Dock = DockStyle.Fill;
            listBtn.Margin = new Padding(0, 9, 0, 9);
            listBtn.Click += delegate { ShowVersionsForCurrent(); };

            installBtn = new NeonButton();
            installBtn.Kind = BtnKind.Secondary;
            installBtn.Text = "安装";
            installBtn.IconKind = 9;
            installBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            installBtn.Radius = 4;
            installBtn.BackColor = Color.Transparent;
            installBtn.Dock = DockStyle.Fill;
            installBtn.Margin = new Padding(0, 9, 0, 9);
            installBtn.Enabled = false;
            installBtn.Click += delegate { InstallDownloadedApk(); };

            stopBtn = new NeonButton();
            stopBtn.Kind = BtnKind.Ghost;
            stopBtn.Text = "停止";
            stopBtn.IconKind = 3;
            stopBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            stopBtn.Radius = 4;
            stopBtn.BackColor = Color.Transparent;
            stopBtn.Dock = DockStyle.Fill;
            stopBtn.Margin = new Padding(0, 9, 0, 9);
            stopBtn.Enabled = false;
            stopBtn.Click += delegate { StopRun(); };

            openBtn = new NeonButton();
            openBtn.Kind = BtnKind.Ghost;
            openBtn.Text = "打开目录";
            openBtn.IconKind = 4;
            openBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            openBtn.Radius = 4;
            openBtn.BackColor = Color.Transparent;
            openBtn.Dock = DockStyle.Fill;
            openBtn.Margin = new Padding(0, 9, 0, 9);
            openBtn.Click += delegate { OpenOutputFolder(); };

            GlassTable outRow = new GlassTable();
            outRow.Dock = DockStyle.Fill;
            outRow.ColumnCount = 13;
            outRow.RowCount = 1;
            outRow.BackColor = Color.Transparent;
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 22f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104f));
            outRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            outRow.Controls.Add(outputTag, 0, 0);
            outRow.Controls.Add(outField, 2, 0);
            outRow.Controls.Add(browseBtn, 4, 0);
            outRow.Controls.Add(listBtn, 6, 0);
            outRow.Controls.Add(installBtn, 8, 0);
            outRow.Controls.Add(stopBtn, 10, 0);
            outRow.Controls.Add(openBtn, 12, 0);

            // ---------- 运行日志 ----------
            GlassPanel logHeadRow = new GlassPanel();
            logHeadRow.Dock = DockStyle.Fill;
            logHeadRow.BackColor = Color.Transparent;

            logHead = new SectionHead();
            logHead.Index = "03";
            logHead.Caption = "运行日志";
            logHead.RightInset = 232;
            logHead.Dock = DockStyle.Fill;

            logLive = new Label();
            logLive.Text = "●   L I V E";
            logLive.ForeColor = Theme.Alpha(120);
            logLive.BackColor = Color.Transparent;
            logLive.Font = new Font("Consolas", 8f, FontStyle.Bold);
            logLive.AutoSize = true;
            logLive.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            copyBtn = new NeonButton();
            copyBtn.Kind = BtnKind.Ghost;
            copyBtn.Text = "复制";
            copyBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            copyBtn.Radius = 3;
            copyBtn.BackColor = Color.Transparent;
            copyBtn.Size = new Size(56, 24);
            copyBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            copyBtn.Click += delegate { CopyLog(); };

            clearBtn = new NeonButton();
            clearBtn.Kind = BtnKind.Ghost;
            clearBtn.Text = "清空";
            clearBtn.Font = Theme.Ui(9f, FontStyle.Regular);
            clearBtn.Radius = 3;
            clearBtn.BackColor = Color.Transparent;
            clearBtn.Size = new Size(56, 24);
            clearBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            clearBtn.Click += delegate { ClearLog(); };

            logLiveTimerHook();
            logHeadRow.Controls.Add(logHead);
            logHeadRow.Controls.Add(logLive);
            logHeadRow.Controls.Add(copyBtn);
            logHeadRow.Controls.Add(clearBtn);
            logHeadRow.Resize += delegate
            {
                int w = logHeadRow.ClientSize.Width;
                clearBtn.Location = new Point(w - 56, 3);
                copyBtn.Location = new Point(w - 56 - 6 - 56, 3);
                logLive.Location = new Point(copyBtn.Left - 12 - logLive.PreferredWidth, 7);
            };

            RoundedPanel console = new RoundedPanel();
            console.Radius = 6;
            console.FillColor = Theme.Surface;
            console.StrokeColor = Theme.Alpha(46);
            console.Dock = DockStyle.Fill;
            console.Margin = new Padding(0, 8, 0, 0);
            consolePanel = console;

            ConsoleHeader consoleHead = new ConsoleHeader();
            consoleHead.Dock = DockStyle.Top;

            consolePad = new GlassPanel();
            consolePad.Dock = DockStyle.Fill;
            consolePad.Padding = new Padding(18, 8, 18, 12);
            consolePad.BackColor = Theme.Surface;

            logBox = new RichTextBox();
            logBox.Dock = DockStyle.Fill;
            logBox.BorderStyle = BorderStyle.None;
            logBox.BackColor = Theme.Surface;
            logBox.ForeColor = Theme.LogText;
            logBox.Font = new Font("Consolas", 10.5f);
            logBox.ReadOnly = true;
            logBox.DetectUrls = false;
            logBox.WordWrap = true;
            logBox.TabStop = false;
            logBox.HideSelection = true;

            logPlaceholder = new Label();
            logPlaceholder.Dock = DockStyle.Fill;
            logPlaceholder.TextAlign = ContentAlignment.MiddleCenter;
            logPlaceholder.BackColor = Theme.Surface;
            logPlaceholder.ForeColor = Theme.Placeholder;
            logPlaceholder.Font = new Font("Consolas", 10f);
            logPlaceholder.Text = "W A I T I N G   F O R   I N P U T";

            consolePad.Controls.Add(logPlaceholder);
            consolePad.Controls.Add(logBox);
            logPlaceholder.BringToFront();
            console.Controls.Add(consolePad);
            console.Controls.Add(consoleHead);

            // ---------- 组装 ----------
            GlassPanel content = new GlassPanel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Color.Transparent;
            content.Padding = Padding.Empty;

            GlassTable body = new GlassTable();
            body.Dock = DockStyle.Fill;
            body.ColumnCount = 1;
            body.RowCount = 10;
            body.BackColor = Color.Transparent;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 64f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 8f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 15f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 1f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 15f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 54f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 15f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            GlassPanel gap1 = new GlassPanel(); gap1.Dock = DockStyle.Fill;
            GlassPanel gap2 = new GlassPanel(); gap2.Dock = DockStyle.Fill;
            GlassPanel gap3 = new GlassPanel(); gap3.Dock = DockStyle.Fill;

            body.Controls.Add(targetHead, 0, 0);
            body.Controls.Add(cmdRow, 0, 1);
            body.Controls.Add(bar, 0, 2);
            body.Controls.Add(gap1, 0, 3);
            body.Controls.Add(rule, 0, 4);
            body.Controls.Add(gap2, 0, 5);
            body.Controls.Add(outRow, 0, 6);
            body.Controls.Add(gap3, 0, 7);
            body.Controls.Add(logHeadRow, 0, 8);
            body.Controls.Add(console, 0, 9);
            content.Controls.Add(body);
            body.Dock = DockStyle.None;
            EventHandler layoutBody = delegate
            {
                int cw = content.ClientSize.Width;
                int chh = content.ClientSize.Height;
                int margin = 40;
                int bw = Math.Max(240, cw - margin * 2);
                body.Bounds = new Rectangle(margin, 8, bw, Math.Max(200, chh - 22));
            };
            content.Resize += layoutBody;
            layoutBody(null, EventArgs.Empty);

            GlassTable main = new GlassTable();
            main.Dock = DockStyle.Fill;
            main.ColumnCount = 1;
            main.RowCount = 3;
            main.BackColor = Color.Transparent;
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 156f));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            main.Controls.Add(header, 0, 0);
            main.Controls.Add(content, 0, 1);
            main.Controls.Add(statusBar, 0, 2);

            GlassTable shell = new GlassTable();
            shell.Dock = DockStyle.Fill;
            shell.ColumnCount = 2;
            shell.RowCount = 1;
            shell.BackColor = Color.Transparent;
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76f));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            shell.Controls.Add(rail, 0, 0);
            shell.Controls.Add(main, 1, 0);

            ChromeBar chrome = new ChromeBar();
            chrome.Dock = DockStyle.Fill;

            ChromeButton chromeMin = new ChromeButton();
            chromeMin.Kind = 0;
            chromeMin.Click += delegate { WindowState = FormWindowState.Minimized; };

            chromeMax = new ChromeButton();
            chromeMax.Kind = 1;
            chromeMax.Click += delegate { ToggleMaximize(); };

            ChromeButton chromeClose = new ChromeButton();
            chromeClose.Kind = 2;
            chromeClose.Click += delegate { Close(); };

            chrome.Controls.Add(chromeMin);
            chrome.Controls.Add(chromeMax);
            chrome.Controls.Add(chromeClose);
            chrome.Resize += delegate
            {
                int w = chrome.ClientSize.Width;
                chromeClose.Location = new Point(w - 46, 0);
                chromeMax.Location = new Point(w - 46 - 46, 0);
                chromeMin.Location = new Point(w - 46 - 46 - 46, 0);
            };
            Resize += delegate
            {
                if (chromeMax != null)
                {
                    chromeMax.Maxed = WindowState == FormWindowState.Maximized;
                    chromeMax.Invalidate();
                }
            };

            GlassTable rootAll = new GlassTable();
            rootAll.Dock = DockStyle.Fill;
            rootAll.ColumnCount = 1;
            rootAll.RowCount = 2;
            rootAll.BackColor = Color.Transparent;
            rootAll.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rootAll.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            rootAll.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            rootAll.Controls.Add(chrome, 0, 0);
            rootAll.Controls.Add(shell, 0, 1);

            Controls.Add(rootAll);

            ApplyLanguage();
            LoadWindowState();
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape && running) StopRun();
            };

            ResumeLayout(false);
            PerformLayout();
        }

        private void logLiveTimerHook()
        {
            liveTimer = new Timer();
            liveTimer.Interval = 900;
            liveTimer.Tick += delegate
            {
                if (logLive == null || logLive.IsDisposed) return;
                bool bright = logLive.ForeColor.A > 140;
                logLive.ForeColor = bright
                    ? Theme.Alpha(90)
                    : Theme.Alpha(185);
            };
            liveTimer.Start();
        }

        private string L(string zh, string en)
        {
            return zhLang ? zh : en;
        }

        private void LoadLanguage()
        {
            string v = ReadConfig("ui_lang.txt");
            if (v.Length > 0) zhLang = v.ToLowerInvariant() != "en";
        }

        private void SaveLanguage()
        {
            WriteConfig("ui_lang.txt", zhLang ? "zh" : "en");
        }

        private void ToggleLanguage()
        {
            zhLang = !zhLang;
            SaveLanguage();
            ApplyLanguage();
        }

        private void LoadTheme()
        {
            string v = ReadConfig("theme.txt");
            Theme.Apply(string.Equals(v, "light", StringComparison.OrdinalIgnoreCase));
        }

        private void SaveTheme()
        {
            WriteConfig("theme.txt", Theme.Light ? "light" : "dark");
        }

        private void ToggleTheme()
        {
            Theme.Apply(!Theme.Light);
            SaveTheme();
            ApplyTheme();
            ApplyLanguage();
            AppendLog(Theme.Light
                ? L("界面主题：白底", "Interface theme: light")
                : L("界面主题：黑底", "Interface theme: dark"), Theme.Muted);
        }

        private Color StatusToneColor()
        {
            if (statusKind == 2) return Theme.Red;
            if (statusKind == 1) return Theme.Amber;
            if (statusKind == 3) return Theme.Muted;
            return Theme.Green;
        }

        private void ApplyTheme()
        {
            BackColor = Theme.Bg;
            if (titleApk != null) titleApk.ForeColor = Theme.Text;
            if (titleCn != null) titleCn.ForeColor = Theme.Text;
            if (headerSubtitle != null) headerSubtitle.ForeColor = Theme.Muted;
            if (kicker != null) kicker.ForeColor = Theme.Muted;
            if (coreLabel != null) coreLabel.ForeColor = Theme.Alpha(146);
            if (metaA != null) metaA.ForeColor = Theme.Alpha(150);
            if (metaB != null) metaB.ForeColor = Theme.Alpha(108);
            if (statusLabel != null) statusLabel.ForeColor = Theme.Text;
            if (statusDot != null) statusDot.ForeColor = StatusToneColor();
            if (srcMeta != null) srcMeta.ForeColor = Theme.Alpha(126);
            if (queueLabel != null) queueLabel.ForeColor = Theme.Alpha(155);
            if (noteLabel != null) noteLabel.ForeColor = Theme.Alpha(120);
            if (versionLabel != null) versionLabel.ForeColor = Theme.Alpha(150);
            if (outputTag != null) outputTag.ForeColor = Theme.Alpha(140);
            if (logLive != null) logLive.ForeColor = Theme.Alpha(120);
            if (logPlaceholder != null)
            {
                logPlaceholder.BackColor = Theme.Surface;
                logPlaceholder.ForeColor = Theme.Placeholder;
            }
            if (titleSep != null)
            {
                titleSep.TopColor = Theme.Alpha(235);
                titleSep.BottomColor = Theme.Alpha(55);
                titleSep.Invalidate();
            }
            if (statusPill != null)
            {
                statusPill.FillColor = Theme.Alpha(10);
                statusPill.StrokeColor = Theme.Alpha(38);
                statusPill.Invalidate();
            }
            if (pkgField != null) pkgField.ApplyTheme();
            if (outField != null) outField.ApplyTheme();
            if (consolePanel != null)
            {
                consolePanel.FillColor = Theme.Surface;
                consolePanel.StrokeColor = Theme.Alpha(46);
                consolePanel.Invalidate();
            }
            if (consolePad != null) consolePad.BackColor = Theme.Surface;
            if (logBox != null)
            {
                logBox.BackColor = Theme.Surface;
                logBox.ForeColor = Theme.LogText;
                RebuildLog();
            }
            if (headerPanel != null) headerPanel.Invalidate();
            Invalidate(true);
        }

        private void LayoutHeaderTitle()
        {
            if (titleApk == null || titleSep == null || titleCn == null) return;
            int x = titleApk.Left + titleApk.PreferredWidth + 16;
            titleSep.Left = x;
            titleCn.Left = x + 18;
            if (headerSubtitle != null && coreLabel != null)
                coreLabel.Left = headerSubtitle.Right + 16;
            if (headerPanel != null)
            {
                int right = titleCn.Right;
                if (coreLabel != null && coreLabel.Right > right) right = coreLabel.Right;
                int rw = right - (titleApk.Left + 2) + 24;
                if (rw < 240) rw = 240;
                headerPanel.RuleWidth = rw;
                headerPanel.Invalidate();
            }
        }

        private void ApplyLanguage()
        {
            Text = "APK Predator";
            titleApk.Text = "APK";
            titleCn.Text = "PREDATOR";
            headerSubtitle.Text = L("极速 APK 获取终端", "ULTRA-FAST APK ACQUISITION");
            coreLabel.Text = "·   APKEEP CORE 1.1.0";
            LayoutHeaderTitle();
            targetHead.Caption = L("目标应用", "TARGET APP");
            logHead.Caption = L("运行日志", "RUN LOG");
            outputTag.Text = L("02 / 保存位置", "02 / SAVE TO");
            if (logLive != null) logLive.Text = "●   L I V E";
            noteLabel.Text = L("第三方 APK 请自行核实安全性", "Verify third-party APKs yourself");
            if (noteLabel.Parent != null)
            {
                int w = noteLabel.Parent.ClientSize.Width;
                int inset = 40;
                noteLabel.Location = new Point(w - inset - noteLabel.PreferredWidth, 6);
                versionLabel.Location = new Point(noteLabel.Left - versionLabel.PreferredWidth - 18, 6);
            }

            pkgField.SetCue(L("输入包名或应用名，例如 微信 / com.tencent.mm",
                              "Package or app name, e.g. WeChat"));
            outField.SetCue(L("选择 APK 保存位置", "Choose APK save folder"));

            searchBtn.Text = L("搜索", "Search");
            if (sourceBtn != null) sourceBtn.Text = L("下载源", "Sources");
            browseBtn.Text = L("浏览", "Browse");
            startBtn.Text = running ? L("加入队列", "Queue") : L("开始下载", "Start Download");
            listBtn.Text = L("版本列表", "Versions");
            if (installBtn != null) installBtn.Text = L("安装", "Install");
            stopBtn.Text = L("停止", "Stop");
            openBtn.Text = L("打开目录", "Open Folder");
            clearBtn.Text = L("清空", "Clear");
            if (copyBtn != null) copyBtn.Text = L("复制", "Copy");
            if (logPlaceholder != null)
                logPlaceholder.Text = L("W A I T I N G   F O R   I N P U T",
                                        "W A I T I N G   F O R   I N P U T");
            langBtn.Text = zhLang ? "EN" : "中文";
            if (themeBtn != null)
                themeBtn.Text = Theme.Light ? L("黑底", "BLACK") : L("白底", "WHITE");

            statusLabel.Text = zhLang ? statusZhText : statusEnText;
            FitStatusPill();
        }

        private static string DefaultOutDir()
        {
            string dir = null;
            try
            {
                // 系统的「下载」已知文件夹；用户把下载目录改到别的盘时这里会跟着变
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}", null);
                        if (v != null)
                        {
                            string s = Environment.ExpandEnvironmentVariables(Convert.ToString(v).Trim());
                            if (s.Length > 0) dir = s;
                        }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(dir))
            {
                try
                {
                    string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string downloads = Path.Combine(profile, "Downloads");
                    dir = Directory.Exists(downloads) ? downloads : profile;
                }
                catch { }
            }
            if (string.IsNullOrEmpty(dir)) dir = ".";
            return dir;
        }

        internal static string ReadConfig(string name)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Program.RegPath, false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue(name);
                        if (v != null) return Convert.ToString(v).Trim();
                    }
                }
            }
            catch { }

            // one-time migration from the old portable .txt files
            string legacy = FindLegacyConfig(name);
            if (legacy != null)
            {
                try
                {
                    string v = File.ReadAllText(legacy, Encoding.UTF8).Trim();
                    WriteConfig(name, v);
                    try { File.Delete(legacy); } catch { }
                    return v;
                }
                catch { }
            }
            return "";
        }

        private static string FindLegacyConfig(string name)
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    string f = Path.Combine(dir, name);
                    if (File.Exists(f)) return f;
                }
                string d = Path.Combine(Program.DataDir, name);
                if (File.Exists(d)) return d;
            }
            catch { }
            return null;
        }

        private static void DeleteLegacyConfig(string name)
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    string f = Path.Combine(dir, name);
                    if (File.Exists(f)) File.Delete(f);
                }
            }
            catch { }
            try
            {
                string f = Path.Combine(Program.DataDir, name);
                if (File.Exists(f)) File.Delete(f);
            }
            catch { }
        }

        internal static void WriteConfig(string name, string value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Program.RegPath))
                {
                    if (k != null)
                        k.SetValue(name, value ?? "", RegistryValueKind.String);
                }
            }
            catch { }
            DeleteLegacyConfig(name);
        }

        internal static void DeleteConfig(string name)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Program.RegPath, true))
                {
                    if (k != null) k.DeleteValue(name, false);
                }
            }
            catch { }
            DeleteLegacyConfig(name);
        }

        private string LoadOutDir()
        {
            string v = ReadConfig("out_dir.txt");
            if (v.Length == 0) return DefaultOutDir();

            // 旧版默认目录（下载\APK下载）自动迁到系统下载目录
            try
            {
                string def = DefaultOutDir();
                string legacy = Path.Combine(def, "APK下载");
                if (string.Equals(Path.GetFullPath(v).TrimEnd('\\'),
                                  Path.GetFullPath(legacy).TrimEnd('\\'),
                                  StringComparison.OrdinalIgnoreCase))
                {
                    WriteConfig("out_dir.txt", def);
                    return def;
                }
            }
            catch { }
            return v;
        }

        private void SaveOutDir()
        {
            try
            {
                string v = outField == null ? "" : outField.Value.Trim();
                if (v.Length == 0)
                {
                    DeleteConfig("out_dir.txt");
                    return;
                }
                WriteConfig("out_dir.txt", v);
            }
            catch { }
        }

        private void FieldKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (sender == pkgField.Input && !IsPackage(NormalizeAppId(pkgField.Value)))
                    SearchApps();
                else
                    StartRun();
            }
        }

        private static bool IsPackage(string s)
        {
            return Regex.IsMatch(s ?? "", @"^[A-Za-z0-9_]+(\.[A-Za-z0-9_]+)+$");
        }

        private void SearchApps()
        {
            if (running) return;
            string q = pkgField.Value.Trim();
            if (q.Length == 0)
            {
                pkgField.Input.Focus();
                return;
            }

            string pkg = NormalizeAppId(q);
            if (IsPackage(pkg))
            {
                ShowVersions(pkg, pkg);
                return;
            }

            using (SearchDialog dlg = new SearchDialog(q, zhLang))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPackage))
                {
                    pkgField.Value = dlg.SelectedPackage;
                    ShowVersions(dlg.SelectedPackage, dlg.SelectedName);
                }
            }
        }

        private void ShowVersionsForCurrent()
        {
            string pkg = NormalizeAppId(pkgField.Value);
            if (!IsPackage(pkg))
            {
                SearchApps();
                return;
            }
            ShowVersions(pkg, pkg);
        }

        private void ShowVersions(string pkg, string name)
        {
            if (apkeepPath == null)
            {
                MessageBox.Show(this, L("apkeep 组件未就绪，无法获取版本。", "apkeep core is not ready."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            using (VersionDialog dlg = new VersionDialog(apkeepPath, pkg, name, "apk-pure", zhLang))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (!string.IsNullOrEmpty(dlg.DirectUrl))
                    {
                        StartDirectDownload(pkg,
                            string.IsNullOrEmpty(dlg.DirectName) ? name : dlg.DirectName,
                            dlg.SelectedVersion, dlg.DirectUrl, dlg.DirectSize, dlg.DirectSource);
                        return;
                    }
                    pendingVersion = dlg.SelectedVersion;
                    StartRun();
                }
            }
        }

        private static string NormalizeAppId(string raw)
        {
            string s = raw == null ? "" : raw.Trim();
            int cut = s.IndexOfAny(new char[] { ' ', '\t', '\u3000', '（', '(' });
            if (cut > 0) s = s.Substring(0, cut);
            return s.Trim();
        }

        private void ManageSources()
        {
            using (SourceDialog dlg = new SourceDialog(zhLang))
            {
                dlg.ShowDialog(this);
            }
            RefreshSourceMeta();
        }

        private void RefreshSourceMeta()
        {
            if (srcMeta == null) return;
            try
            {
                int n = CustomSources.Load().Count;
                srcMeta.Text = n == 0
                    ? "CN FIRST  /  APKPURE  /  AUTO"
                    : "CN FIRST  /  " + n + " CUSTOM";
            }
            catch { }
        }

        private void BrowseOutput()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = L("选择 APK 保存位置", "Choose the folder to save APKs");
                string cur = outField.Value.Trim();
                if (Directory.Exists(cur)) dlg.SelectedPath = cur;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    outField.Value = dlg.SelectedPath;
                    SaveOutDir();
                }
            }
        }

        private void OpenOutputFolder()
        {
            string d = outField.Value.Trim();
            if (d.Length == 0 || !Directory.Exists(d))
            {
                MessageBox.Show(this, L("文件夹还不存在，请先下载一次，或点「浏览」选择一个位置。",
                                        "The folder does not exist yet. Download once first, or click Browse to pick a location."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try { Process.Start("explorer.exe", "\"" + d + "\""); }
            catch (Exception ex)
            {
                MessageBox.Show(this, L("无法打开文件夹：", "Cannot open the folder: ") + ex.Message,
                    "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void StartRun()
        {
            if (installing) return;
            if (apkeepPath == null)
            {
                MessageBox.Show(this, L("apkeep 组件未就绪，无法运行。", "apkeep core is not ready."),
                    "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string appId = NormalizeAppId(pkgField.Value);
            if (!IsPackage(appId))
            {
                SearchApps();
                return;
            }

            string ver = pendingVersion == null ? "" : pendingVersion.Trim();
            if (ver.Length > 0 && !Regex.IsMatch(ver, @"^[A-Za-z0-9._-]+$")) ver = "";

            string src = "apk-pure";

            string outDir = outField.Value.Trim();
            if (outDir.Length == 0)
            {
                outDir = DefaultOutDir();
                outField.Value = outDir;
            }
            try
            {
                Directory.CreateDirectory(outDir);
                SaveOutDir();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, L("无法创建保存文件夹：", "Cannot create the save folder: ") + ex.Message,
                    "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            DownloadJob job = new DownloadJob();
            job.AppId = appId;
            job.Version = ver;
            job.Source = src;
            job.OutDir = outDir;
            pendingVersion = "";
            if (ver.Length == 0 && TryDomesticLatest(appId, job)) return;
            EnqueueOrRun(job);
        }

        /// <summary>手动开始下载且未指定版本时，先查 应用宝 → 豌豆荚 → F-Droid，查不到再走 APKPure。</summary>
        private bool TryDomesticLatest(string appId, DownloadJob fallback)
        {
            SetStatus("正在检查国内源…", "Checking China sources…", Theme.Amber);
            Task.Factory.StartNew(delegate
            {
                YybInfo yyb = null;
                WandoujiaInfo wandoujia = null;
                FdroidInfo fdroid = null;
                try { yyb = YybSource.Fetch(appId); } catch { }
                if (yyb == null || !yyb.Ok)
                {
                    try { wandoujia = WandoujiaSource.Fetch(appId); } catch { }
                }
                if ((yyb == null || !yyb.Ok) && (wandoujia == null || !wandoujia.Ok))
                {
                    try { fdroid = FdroidSource.Fetch(appId); } catch { }
                }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        if (yyb != null && yyb.Ok)
                        {
                            StartDirectDownload(appId,
                                yyb.Name.Length > 0 ? yyb.Name : appId,
                                yyb.Version, yyb.Url, yyb.Size, L("应用宝", "Tencent MyApp"));
                            return;
                        }
                        if (wandoujia != null && wandoujia.Ok)
                        {
                            StartDirectDownload(appId,
                                wandoujia.Name.Length > 0 ? wandoujia.Name : appId,
                                wandoujia.Version, wandoujia.Url, wandoujia.Size, L("豌豆荚", "Wandoujia"));
                            return;
                        }
                        if (fdroid != null && fdroid.Ok)
                        {
                            StartDirectDownload(appId,
                                fdroid.Name.Length > 0 ? fdroid.Name : appId,
                                fdroid.Version, fdroid.Url, fdroid.Size,
                                L("F-Droid（清华镜像）", "F-Droid (TUNA mirror)"));
                            return;
                        }
                        EnqueueOrRun(fallback);
                    }));
                }
                catch { }
            });
            return true;
        }

        private void EnqueueOrRun(DownloadJob job)
        {
            if (job == null) return;
            if (running || activeJob != null)
            {
                jobQueue.Enqueue(job);
                UpdateQueueLabel();
                string tag = job.IsDirect
                    ? job.AppName + (job.Version.Length > 0 ? "  " + job.Version : "")
                    : job.AppId + (job.Version.Length > 0 ? "@" + job.Version : "");
                AppendLog(L("已加入队列（" + jobQueue.Count + "）：", "Queued (" + jobQueue.Count + "): ") + tag,
                          Theme.Muted);
                return;
            }
            StartJob(job);
        }

        private void StartJob(DownloadJob job)
        {
            ClearInstallTarget();
            activeJob = job;
            UpdateQueueLabel();
            if (job.IsDirect) RunDirectJob(job);
            else RunApkeepJob(job);
        }

        private void RunApkeepJob(DownloadJob job)
        {
            string appArg = job.AppId + (job.Version.Length > 0 ? "@" + job.Version : "");
            string extra = job.Source == "apk-pure" ? " -o acknowledge_dangers=true" : "";
            string args = "-a \"" + appArg + "\" -d " + job.Source +
                          extra + " \"" + job.OutDir + "\"";

            lastStart = DateTime.Now;
            stopRequested = false;

            AppendLog("", Theme.Muted);
            AppendLog(L("开始下载：", "Downloading: ")
                      + appArg + L("    来源：", "    Source: ") + Shared.SourceLabel(job.Source), Theme.AccentA);

            SetRunning(true);
            StartApkProgress(job.OutDir);

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = apkeepPath;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            psi.WorkingDirectory = job.OutDir;

            Process p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                AppendLog(e.Data, Theme.Amber);
                TryApkPercent(e.Data);
            };
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                AppendLog(e.Data, Theme.Red);
                TryApkPercent(e.Data);
            };
            p.Exited += delegate(object s, EventArgs e)
            {
                int code = -1;
                try { code = p.ExitCode; } catch { }
                try { p.Dispose(); } catch { }
                try { BeginInvoke(new Action<int>(Finish), code); }
                catch { }
            };

            try
            {
                current = p;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                current = null;
                SetRunning(false);
                StopApkProgress();
                AppendLog(L("启动失败：", "Launch failed: ") + ex.Message, Theme.Red);
                MessageBox.Show(this, L("无法启动下载进程：", "Cannot start the download process: ") + ex.Message,
                    "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                activeJob = null;
                UpdateQueueLabel();
                if (jobQueue.Count > 0) BeginInvoke(new Action(StartNextJob));
            }
        }

        private void StartDirectDownload(string pkg, string appName, string version, string url, long size, string sourceLabel)
        {
            string outDir = outField.Value.Trim();
            if (outDir.Length == 0)
            {
                outDir = DefaultOutDir();
                outField.Value = outDir;
            }
            try
            {
                Directory.CreateDirectory(outDir);
                SaveOutDir();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, L("无法创建保存文件夹：", "Cannot create the save folder: ") + ex.Message,
                    "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            DownloadJob job = new DownloadJob();
            job.IsDirect = true;
            job.AppId = pkg;
            job.AppName = appName;
            job.Version = version ?? "";
            job.Url = url;
            job.Size = size;
            job.OutDir = outDir;
            job.SourceLabel = string.IsNullOrEmpty(sourceLabel) ? L("应用宝", "Tencent MyApp") : sourceLabel;
            // 记录用过的直链源，失败时按「自定义源 → 应用宝 → 豌豆荚 → F-Droid → Aptoide」继续换
            List<CustomSource> customs = CustomSources.Load();
            job.CustomIndex = customs.Count;
            job.TriedMyApp = false;
            job.TriedWandoujia = false;
            job.TriedFdroid = false;
            job.TriedAptoide = false;
            if (job.SourceLabel.IndexOf("Aptoide", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                job.TriedAptoide = true;
            }
            else if (job.SourceLabel.IndexOf("应用宝", StringComparison.Ordinal) >= 0 ||
                     job.SourceLabel.IndexOf("Tencent MyApp", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                job.TriedMyApp = true;
            }
            else if (job.SourceLabel.IndexOf("豌豆荚", StringComparison.Ordinal) >= 0 ||
                     job.SourceLabel.IndexOf("Wandoujia", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                job.TriedWandoujia = true;
            }
            else if (job.SourceLabel.IndexOf("F-Droid", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                job.TriedFdroid = true;
            }
            else
            {
                int used = CustomSources.IndexOf(customs, job.SourceLabel);
                if (used >= 0) job.CustomIndex = used + 1;
            }
            EnqueueOrRun(job);
        }

        private void RunDirectJob(DownloadJob job)
        {
            string safeVer = Regex.Replace(
                string.IsNullOrEmpty(job.Version) ? "latest" : job.Version, "[^A-Za-z0-9._-]", "_");
            string target = Path.Combine(job.OutDir, job.AppId + "_" + safeVer + ".apk");

            lastStart = DateTime.Now;
            stopRequested = false;

            AppendLog("", Theme.Muted);
            AppendLog(L("开始下载（" + job.SourceLabel + "）：", "Downloading (" + job.SourceLabel + "): ")
                      + job.AppName + (job.Version.Length > 0 ? "  " + job.Version : ""), Theme.AccentA);
            AppendLog(L("来源：" + job.SourceLabel +
                        (job.Size > 0 ? "，直链 " + FormatSize(job.Size) : "，大小未知"),
                        "Source: " + job.SourceLabel +
                        (job.Size > 0 ? ", direct link " + FormatSize(job.Size) : ", unknown size")),
                      Theme.Muted);

            System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource();
            directCts = cts;
            System.Threading.CancellationToken token = cts.Token;

            SetRunning(true);

            Task.Factory.StartNew(delegate
            {
                DateTime lastSample = DateTime.UtcNow;
                DateTime lastUi = DateTime.MinValue;
                long lastBytes = 0;
                int lastPct = -1;
                double speed = 0;

                DirectDownload.ToFileEx(job.Url, target, job.Size, delegate(long done, long total)
                {
                    DateTime now = DateTime.UtcNow;
                    double secs = (now - lastSample).TotalSeconds;
                    if (secs >= 0.35)
                    {
                        speed = (done - lastBytes) / secs;
                        lastBytes = done;
                        lastSample = now;
                    }
                    int pct = total > 0 ? (int)(done * 100L / total) : 0;
                    if (pct > 100) pct = 100;

                    if (pct == lastPct && (now - lastUi).TotalMilliseconds < 450) return;
                    lastPct = pct;
                    lastUi = now;

                    long remain = total > 0 ? Math.Max(0, total - done) : 0;
                    string eta = FormatEta(remain, speed);
                    double sp = speed;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (!running || activeJob != job) return;
                            if (total > 0) bar.SetProgress(pct);
                            else bar.SetIndeterminate();
                            string text = L(
                                "下载中 " + pct + "% · " + FormatSize(done) +
                                (total > 0 ? " / " + FormatSize(total) : "") +
                                (sp > 1024 ? " · " + FormatSpeed(sp) : "") +
                                (eta.Length > 0 ? " · 剩余 " + eta : ""),
                                "Downloading " + pct + "% · " + FormatSize(done) +
                                (total > 0 ? " / " + FormatSize(total) : "") +
                                (sp > 1024 ? " · " + FormatSpeed(sp) : "") +
                                (eta.Length > 0 ? " · ETA " + eta : ""));
                            SetStatus(text, text, Theme.Amber);
                        }));
                    }
                    catch { }
                }, token);
            }).ContinueWith(delegate(Task t)
            {
                bool canceled = token.IsCancellationRequested;
                Exception err = null;
                if (t.IsFaulted && t.Exception != null)
                {
                    AggregateException ae = t.Exception;
                    err = ae.InnerExceptions.Count > 0 ? ae.InnerExceptions[0] : ae;
                }
                try
                {
                    BeginInvoke(new Action(delegate { FinishDirect(canceled, err); }));
                }
                catch { }
            });
        }

        private void FinishDirect(bool canceled, Exception error)
        {
            if (IsDisposed) return;
            DownloadJob job = activeJob;
            if (directCts != null)
            {
                try { directCts.Dispose(); } catch { }
                directCts = null;
            }
            SetRunning(false);

            if (error == null && !canceled)
            {
                FileInfo saved = NewestPackage(job == null ? outField.Value.Trim() : job.OutDir);
                if (saved == null)
                {
                    AppendLog(L("直链没有产出安装包文件。", "The direct link produced no package file."), Theme.Red);
                    if (RetryOrFallback(job)) return;
                    SetStatus("失败", "Failed", Theme.Red);
                    AppendLog(L("安装包不可用，本次下载已中止。", "Package unusable; download aborted."), Theme.Muted);
                    CompleteActiveJob();
                    return;
                }
                if (!Shared.IsValidArchive(saved.FullName))
                {
                    if (RecoverBrokenPackage(job, saved)) return;
                    SetStatus("失败", "Failed", Theme.Red);
                    AppendLog(L("安装包不可用，本次下载已中止。", "Package unusable; download aborted."), Theme.Muted);
                    CompleteActiveJob();
                    return;
                }
                SetStatus("完成", "Done", Theme.Green);
                AppendLog(L("下载完成。", "Download finished."), Theme.Green);
                openBtn.Enabled = true;
                ReportSavedFiles(job == null ? outField.Value.Trim() : job.OutDir);
            }
            else if (canceled)
            {
                SetStatus("已取消", "Canceled", Theme.Amber);
                AppendLog(L("下载已取消。", "Download canceled."), Theme.Amber);
            }
            else
            {
                SetStatus("失败", "Failed", Theme.Red);
                AppendLog(L("下载失败：", "Download failed: ") + (error == null ? "" : error.Message), Theme.Red);
                if (job != null && FallbackToDirect(job)) return;
                AppendLog(L("可点击「搜索」重新打开版本列表再试，或换一个应用。",
                            "Open the version list again and retry, or try another app."), Theme.Muted);
            }
            CompleteActiveJob();
        }

        private void TryApkPercent(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            Match m = Regex.Match(line, "(\\d{1,3})\\s?%");
            if (!m.Success) return;
            int pct;
            if (!int.TryParse(m.Groups[1].Value, out pct)) return;
            if (pct < 0 || pct > 100) return;
            apkProgressDeterminate = true;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (running) bar.SetProgress(pct);
                }));
            }
            catch { }
        }

        private void StartApkProgress(string dir)
        {
            StopApkProgress();
            apkProgressDir = dir;
            apkProgressSince = DateTime.Now.AddSeconds(-4);
            apkProgressLastBytes = 0;
            apkProgressLastTick = DateTime.UtcNow;
            apkProgressDeterminate = false;
            if (apkProgressTimer == null)
            {
                apkProgressTimer = new Timer();
                apkProgressTimer.Interval = 1000;
                apkProgressTimer.Tick += delegate { OnApkProgressTick(); };
            }
            apkProgressTimer.Start();
        }

        private void StopApkProgress()
        {
            if (apkProgressTimer != null) apkProgressTimer.Stop();
        }

        private void OnApkProgressTick()
        {
            if (!running || activeJob == null || activeJob.IsDirect) return;
            try
            {
                long sum = 0;
                if (Directory.Exists(apkProgressDir))
                {
                    FileInfo[] files = new DirectoryInfo(apkProgressDir).GetFiles();
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (!Shared.IsPackageFile(files[i].Name)) continue;
                        if (files[i].LastWriteTime < apkProgressSince) continue;
                        sum += files[i].Length;
                    }
                }
                DateTime now = DateTime.UtcNow;
                double secs = (now - apkProgressLastTick).TotalSeconds;
                double speed = 0;
                if (secs > 0.25)
                {
                    speed = Math.Max(0, (sum - apkProgressLastBytes) / secs);
                    apkProgressLastBytes = sum;
                    apkProgressLastTick = now;
                }
                if (sum > 0)
                {
                    if (!apkProgressDeterminate) bar.SetIndeterminate();
                    string text = L(
                        "正在下载 · 已写入 " + FormatSize(sum) +
                        (speed > 1024 ? " · " + FormatSpeed(speed) : ""),
                        "Downloading · " + FormatSize(sum) +
                        (speed > 1024 ? " · " + FormatSpeed(speed) : ""));
                    SetStatus(text, text, Theme.Amber);
                }
            }
            catch { }
        }

        private void CompleteActiveJob()
        {
            StopApkProgress();
            activeJob = null;
            UpdateQueueLabel();
            if (jobQueue.Count > 0)
            {
                try { BeginInvoke(new Action(StartNextJob)); }
                catch { }
            }
        }

        private void StartNextJob()
        {
            if (running || activeJob != null || jobQueue.Count == 0) return;
            DownloadJob job = jobQueue.Dequeue();
            UpdateQueueLabel();
            StartJob(job);
        }

        private void UpdateQueueLabel()
        {
            if (queueLabel == null) return;
            int n = jobQueue.Count;
            if (n > 0)
            {
                queueLabel.Text = "QUEUE " + n;
                queueLabel.Visible = true;
                if (srcMeta != null)
                    queueLabel.Location = new Point(srcMeta.Right + 14, 7);
            }
            else
            {
                queueLabel.Visible = false;
            }
            if (stopBtn != null) stopBtn.Enabled = running || n > 0;
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond < 1) return "0 B/s";
            return FormatSize((long)bytesPerSecond) + "/s";
        }

        private static string FormatEta(long remainingBytes, double bytesPerSecond)
        {
            if (remainingBytes <= 0 || bytesPerSecond <= 1) return "";
            int s = (int)Math.Ceiling(remainingBytes / bytesPerSecond);
            if (s < 60) return s + "s";
            if (s < 3600) return (s / 60) + "m " + (s % 60) + "s";
            return (s / 3600) + "h " + ((s % 3600) / 60) + "m";
        }
        private sealed class InstallPrepareResult
        {
            public string Adb;
            public List<AdbDevice> Devices;
            public string Error;
        }

        private sealed class InstallRunResult
        {
            public string InstallError;
            public string LaunchOutput;
            public string Notice;
            public bool MissingInstaller;
        }

        private void SetInstallBusy(bool busy)
        {
            installing = busy;
            if (installBtn != null)
                installBtn.Enabled = !busy && !string.IsNullOrEmpty(lastApkPath) && File.Exists(lastApkPath);
            if (startBtn != null) startBtn.Enabled = !busy && apkeepPath != null;
            if (listBtn != null) listBtn.Enabled = !busy && apkeepPath != null;
            if (searchBtn != null) searchBtn.Enabled = !busy;
            if (browseBtn != null) browseBtn.Enabled = !busy;
            if (pkgField != null) pkgField.Input.Enabled = !busy;
        }

        private void InstallDownloadedApk()
        {
            if (installing || running) return;
            string apk = lastApkPath;
            if (string.IsNullOrEmpty(apk) || !File.Exists(apk))
            {
                MessageBox.Show(this,
                    L("没有可安装的 APK，请先完成一次下载。",
                      "No APK to install. Finish a download first."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string packageExt = Shared.PackageExt(apk);
            if (packageExt.Length == 0)
            {
                MessageBox.Show(this,
                    L("当前支持 .apk、.xapk 和 .apks 安装包。",
                      "Supported package types: .apk, .xapk and .apks."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (packageExt != ".apk")
            {
                AppendLog(L("检测到分包安装包，将使用分包安装逻辑。",
                            "Split package detected; using split-install logic."), Theme.Muted);
            }

            InstallerOption option;
            using (InstallerDialog picker = new InstallerDialog(zhLang, ReadConfig("installer.txt")))
            {
                if (picker.ShowDialog(this) != DialogResult.OK || picker.Selected == null)
                    return;
                option = picker.Selected;
            }
            WriteConfig("installer.txt", option.Id);

            string package = lastApkPackage;
            if (packageExt != ".apk" && option.Kind == InstallerKind.ApkStart)
            {
                MessageBox.Show(this,
                    L("ApkStart 当前不支持 XAPK/APKS 分包。请选择“内置 ADB”或手机端 XAPK 安装器。",
                      "ApkStart does not currently support XAPK/APKS. Choose Built-in ADB or an on-device XAPK installer."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (option.Kind == InstallerKind.DragDrop)
            {
                OpenApkLocation(apk);
                return;
            }
            if (option.Kind == InstallerKind.ApkStart)
            {
                RunApkStart(apk);
                return;
            }
            StartAdbInstall(option, apk, package);
        }

        private void OpenApkLocation(string apk)
        {
            try
            {
                Process.Start("explorer.exe", "/select,\"" + apk + "\"");
                SetStatus("已打开文件位置", "Folder opened", Theme.Muted);
                AppendLog(L("已打开安装包所在文件夹。请把文件拖入已启动的模拟器窗口完成安装。",
                            "Opened the package folder. Drag the file into a running emulator window."),
                          Theme.Muted);
            }
            catch (Exception ex)
            {
                FinishInstall(L("无法打开文件夹：", "Cannot open folder: ") + ex.Message);
            }
        }

        private sealed class ApkStartInstallResult
        {
            public string Error;
            public string Output;
        }

        private void RunApkStart(string apk)
        {
            if (string.IsNullOrEmpty(ApkStartTool.FindExecutable()) &&
                !ApkStartTool.HasApkStartAssociation())
            {
                DialogResult answer = MessageBox.Show(this,
                    L("未检测到 ApkStart。\n\n是否由软件内置安装 ApkStart 运行环境？\n首次安装约 4 GB，需要开启 Windows 虚拟机平台。安装完成后会自动打开当前 APK。",
                      "ApkStart is not installed.\n\nInstall the ApkStart runtime from this app?\nAbout 4 GB on first install and Windows Virtual Machine Platform is required. The APK will open when finished."),
                    "APK Predator", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
                InstallApkStart(apk);
                return;
            }

            SetInstallBusy(true);
            SetStatus("正在启动 ApkStart…", "Starting ApkStart…", Theme.Amber);
            AppendLog("", Theme.Muted);
            AppendLog(L("安装器：ApkStart · ", "Installer: ApkStart · ") + Path.GetFileName(apk),
                      Theme.AccentA);

            Task.Factory.StartNew(delegate
            {
                return ApkStartTool.Open(apk);
            }).ContinueWith(delegate(Task<string> t)
            {
                if (IsDisposed) return;
                string error;
                try { error = t.Result; }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate { OnApkStartDone(error); }));
                }
                catch { }
            });
        }

        private void InstallApkStart(string apk)
        {
            SetInstallBusy(true);
            SetStatus("正在安装 ApkStart 运行环境…", "Installing ApkStart runtime…", Theme.Amber);
            AppendLog("", Theme.Muted);
            AppendLog(L("安装器：ApkStart（软件内置安装）",
                        "Installer: ApkStart (built-in setup)"), Theme.AccentA);
            AppendLog(L("首次安装约 4 GB，请保持网络连接。",
                        "First install is about 4 GB. Keep the network connected."), Theme.Muted);

            Task.Factory.StartNew(delegate
            {
                ApkStartInstallResult r = new ApkStartInstallResult();
                try
                {
                    string output;
                    r.Error = ApkStartTool.Install(out output);
                    r.Output = output;
                }
                catch (Exception ex)
                {
                    r.Error = ex.Message;
                }
                return r;
            }).ContinueWith(delegate(Task<ApkStartInstallResult> t)
            {
                if (IsDisposed) return;
                ApkStartInstallResult r;
                try { r = t.Result; }
                catch (Exception ex) { r = new ApkStartInstallResult(); r.Error = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate { OnApkStartInstallDone(r, apk); }));
                }
                catch { }
            });
        }

        private void OnApkStartInstallDone(ApkStartInstallResult r, string apk)
        {
            if (IsDisposed) return;
            SetInstallBusy(false);

            if (r != null && !string.IsNullOrEmpty(r.Error))
            {
                if (r.Error.IndexOf("winget", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SetStatus("需要手动安装", "Manual install required", Theme.Amber);
                    string storeError = ApkStartTool.OpenStore();
                    AppendLog(storeError.Length == 0
                        ? L("已打开 Microsoft Store。请点击安装 ApkStart，完成后重试。",
                            "Microsoft Store opened. Install ApkStart, then retry.")
                        : L("无法打开 Microsoft Store：", "Cannot open Microsoft Store: ") + storeError,
                        Theme.Muted);
                    return;
                }
                SetStatus("ApkStart 安装失败", "ApkStart install failed", Theme.Red);
                AppendLog(L("ApkStart 安装失败：", "ApkStart install failed: ") +
                          Shared.Shorten(r.Error, 240), Theme.Red);
                MessageBox.Show(this,
                    L("ApkStart 安装失败。请检查网络、Microsoft Store 和虚拟机平台设置后重试。",
                      "ApkStart installation failed. Check the network, Microsoft Store and Virtual Machine Platform, then retry."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string openError = ApkStartTool.Open(apk);
            if (string.IsNullOrEmpty(openError))
            {
                SetStatus("ApkStart 已就绪", "ApkStart ready", Theme.Green);
                AppendLog(L("ApkStart 安装完成，已打开当前 APK。",
                            "ApkStart installed; the APK was opened."), Theme.Green);
                return;
            }

            if (ApkStartTool.HasApkStartAssociation())
            {
                string shellError = ApkStartTool.OpenViaShell(apk);
                if (string.IsNullOrEmpty(shellError))
                {
                    SetStatus("ApkStart 已就绪", "ApkStart ready", Theme.Green);
                    AppendLog(L("ApkStart 安装完成，已通过系统关联打开 APK。",
                                "ApkStart installed; opened the APK through its file association."), Theme.Green);
                    return;
                }
            }

            SetStatus("ApkStart 已安装", "ApkStart installed", Theme.Amber);
            AppendLog(L("ApkStart 安装命令已完成，但尚未检测到启动程序。请稍候重新点击“安装”。",
                        "The ApkStart install command finished, but the launcher is not visible yet. Wait a moment and click Install again."),
                      Theme.Muted);
            if (r != null && !string.IsNullOrEmpty(r.Output))
                AppendLog(Shared.Shorten(r.Output, 240), Theme.Muted);
        }

        private void OnApkStartDone(string error)
        {
            if (IsDisposed) return;
            SetInstallBusy(false);
            if (!string.IsNullOrEmpty(error))
            {
                SetStatus("未启动 ApkStart", "ApkStart not started", Theme.Amber);
                AppendLog(L("无法启动 ApkStart：", "Cannot start ApkStart: ") + Shared.Shorten(error, 180),
                          Theme.Muted);
                MessageBox.Show(this,
                    L("无法启动 ApkStart。请稍后重试，或改用 ADB / 模拟器安装。",
                      "Cannot start ApkStart. Retry in a moment, or use ADB / an emulator instead."),
                    "APK Predator", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SetStatus("已交给 ApkStart", "Sent to ApkStart", Theme.Green);
            AppendLog(L("已交给 ApkStart / 系统默认 APK 程序。",
                        "Handed off to ApkStart / the default APK handler."), Theme.Green);
            AppendLog(L("若弹出“打开方式”，请选择 ApkStart。",
                        "If Windows asks how to open it, choose ApkStart."), Theme.Muted);
        }

        private void StartAdbInstall(InstallerOption option, string apk, string package)
        {
            SetInstallBusy(true);
            SetStatus("正在查找安卓设备…", "Looking for Android device…", Theme.Amber);
            AppendLog("", Theme.Muted);
            AppendLog(L("安装器：", "Installer: ") + (zhLang ? option.NameZh : option.NameEn) +
                      " · " + Path.GetFileName(apk), Theme.AccentA);

            Task.Factory.StartNew(delegate
            {
                InstallPrepareResult r = new InstallPrepareResult();
                try
                {
                    r.Adb = AdbTool.FindAdb();
                    if (r.Adb == null) return r;

                    r.Devices = AdbTool.Devices(r.Adb);
                    bool ready = false;
                    for (int i = 0; i < r.Devices.Count; i++)
                        if (r.Devices[i].State == "device") ready = true;

                    if (!ready)
                    {
                        if (option.Id == "adb-auto")
                            AdbTool.ConnectEmulators(r.Adb);
                        else if (option.Ports != null && option.Ports.Length > 0)
                            AdbTool.ConnectPorts(r.Adb, option.Ports);
                        else if (option.Kind == InstallerKind.DeviceApp)
                            AdbTool.ConnectEmulators(r.Adb);
                        r.Devices = AdbTool.Devices(r.Adb);
                    }
                }
                catch (Exception ex)
                {
                    r.Error = ex.Message;
                }
                return r;
            }).ContinueWith(delegate(Task<InstallPrepareResult> t)
            {
                if (IsDisposed) return;
                InstallPrepareResult r;
                try { r = t.Result; }
                catch (Exception ex) { r = new InstallPrepareResult(); r.Error = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate { OnInstallDevices(r, option, apk, package); }));
                }
                catch { }
            });
        }

        private void OnInstallDevices(InstallPrepareResult r, InstallerOption option, string apk, string package)
        {
            if (IsDisposed) return;
            if (r == null || !string.IsNullOrEmpty(r.Error))
            {
                FinishInstall(L("adb 调用失败：", "adb error: ") +
                              (r == null ? "unknown" : r.Error));
                return;
            }
            if (string.IsNullOrEmpty(r.Adb))
            {
                FinishInstall(L(
                    "未找到 adb。请安装 Android platform-tools，或安装并启动 MuMu / 雷电 / BlueStacks / 夜神等模拟器后重试。",
                    "adb was not found. Install Android platform-tools, or start an emulator (MuMu, LDPlayer, BlueStacks, Nox) and retry."));
                return;
            }

            List<AdbDevice> ready = new List<AdbDevice>();
            bool unauthorized = false;
            for (int i = 0; i < r.Devices.Count; i++)
            {
                if (r.Devices[i].State == "device")
                {
                    if (option.Kind != InstallerKind.Adb ||
                        AdbTool.MatchesProfile(option.Id, r.Devices[i]))
                        ready.Add(r.Devices[i]);
                }
                else if (r.Devices[i].State == "unauthorized") unauthorized = true;
            }

            if (ready.Count == 0)
            {
                if (option.Id == "adb-yyb")
                {
                    HandOffToMyApp(apk);
                    return;
                }
                string profile = zhLang ? option.NameZh : option.NameEn;
                if (unauthorized)
                {
                    FinishInstall(L("检测到设备但尚未授权。请在手机上允许 USB 调试授权后重试。",
                                    "A device is connected but not authorized. Allow USB debugging on it and retry."));
                }
                else if (option.Id == "adb-phone")
                {
                    FinishInstall(L("未检测到 USB 手机。请连接手机、开启 USB 调试并允许授权后重试。",
                                    "No USB phone found. Connect a phone, enable USB debugging, and allow authorization."));
                }
                else if (option.Id == "adb-wsa")
                {
                    FinishInstall(L("未连接到 WSA。请先启动 Windows 安卓子系统并开启开发人员模式，然后重试。",
                                    "WSA is not connected. Start Windows Subsystem for Android, enable developer mode, then retry."));
                }
                else if (option.Id == "adb-auto")
                {
                    FinishInstall(L("未检测到安卓设备。请先启动模拟器，或连接手机并开启 USB 调试后重试。",
                                    "No Android device found. Start an emulator, or connect a phone with USB debugging enabled."));
                }
                else
                {
                    FinishInstall(L("未检测到 " + profile + "。请先启动它，并确认 ADB 调试已开启后重试。",
                                    "No device found for " + profile + ". Start it and enable ADB debugging, then retry."));
                }
                return;
            }

            if (ready.Count == 1)
            {
                RunOnDevice(option, r.Adb, ready[0], apk, package);
                return;
            }

            using (DeviceDialog dlg = new DeviceDialog(ready, zhLang))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Selected != null)
                    RunOnDevice(option, r.Adb, dlg.Selected, apk, package);
                else
                    CancelInstall();
            }
        }

        private void RunOnDevice(InstallerOption option, string adb, AdbDevice device, string apk, string package)
        {
            if (option.Kind == InstallerKind.DeviceApp)
                StartDeviceInstaller(option, adb, device, apk, package);
            else
                StartInstall(adb, device, apk, package);
        }

        private void StartInstall(string adb, AdbDevice device, string apk, string package)
        {
            SetStatus("正在安装到 " + device.ToString() + "…",
                      "Installing to " + device.ToString() + "…", Theme.Amber);
            AppendLog(L("安装到设备：", "Installing to: ") + device.ToString(), Theme.AccentA);

            Task.Factory.StartNew(delegate
            {
                InstallRunResult r = new InstallRunResult();
                try
                {
                    r.InstallError = AdbTool.InstallPackage(adb, device.Serial, apk, package);
                    if (string.IsNullOrEmpty(r.InstallError))
                        r.LaunchOutput = AdbTool.Launch(adb, device.Serial, package);
                }
                catch (Exception ex)
                {
                    r.InstallError = ex.Message;
                }
                return r;
            }).ContinueWith(delegate(Task<InstallRunResult> t)
            {
                if (IsDisposed) return;
                InstallRunResult r;
                try { r = t.Result; }
                catch (Exception ex) { r = new InstallRunResult(); r.InstallError = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate { OnInstallDone(r, package); }));
                }
                catch { }
            });
        }

        private void StartDeviceInstaller(InstallerOption option, string adb, AdbDevice device, string apk, string package)
        {
            string name = zhLang ? option.NameZh : option.NameEn;
            SetStatus("正在推送到 " + device.ToString() + "…",
                      "Pushing to " + device.ToString() + "…", Theme.Amber);
            AppendLog(L("使用 " + name + " 安装到：", "Using " + name + " on: ") + device.ToString(),
                      Theme.AccentA);

            Task.Factory.StartNew(delegate
            {
                InstallRunResult r = new InstallRunResult();
                try
                {
                    string remote = AdbTool.RemoteApkPath(package, apk);
                    string pushError = AdbTool.Push(adb, device.Serial, apk, remote);
                    if (!string.IsNullOrEmpty(pushError))
                    {
                        r.InstallError = pushError;
                        return r;
                    }

                    string found = "";
                    if (option.Packages != null)
                    {
                        for (int i = 0; i < option.Packages.Length; i++)
                        {
                            if (AdbTool.PackageExists(adb, device.Serial, option.Packages[i]))
                            {
                                found = option.Packages[i];
                                break;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(found))
                    {
                        r.MissingInstaller = true;
                        r.Notice = L(
                            "APK 已推送到 " + remote + "，但手机未安装 " + name +
                            "。请先在手机安装它，或改用 ADB 安装。",
                            "APK pushed to " + remote + ", but " + name +
                            " is not installed on the phone. Install it or use ADB instead.");
                    }
                    else
                    {
                        r.LaunchOutput = AdbTool.OpenApkWith(adb, device.Serial, remote, found);
                        r.Notice = L(
                            "APK 已推送到 " + remote + "，请在手机上用 " + name + " 完成安装。",
                            "APK pushed to " + remote + ". Complete the install with " +
                            name + " on the phone.");
                    }
                }
                catch (Exception ex)
                {
                    r.InstallError = ex.Message;
                }
                return r;
            }).ContinueWith(delegate(Task<InstallRunResult> t)
            {
                if (IsDisposed) return;
                InstallRunResult r;
                try { r = t.Result; }
                catch (Exception ex) { r = new InstallRunResult(); r.InstallError = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate { OnDeviceInstallDone(r, option); }));
                }
                catch { }
            });
        }

        private void OnDeviceInstallDone(InstallRunResult r, InstallerOption option)
        {
            if (IsDisposed) return;
            SetInstallBusy(false);
            if (r == null || !string.IsNullOrEmpty(r.InstallError))
            {
                SetStatus("推送失败", "Push failed", Theme.Red);
                AppendLog(L("推送到手机失败：", "Push to phone failed: ") +
                          (r == null ? "unknown" : Shared.Shorten(r.InstallError, 180)), Theme.Red);
                return;
            }

            SetStatus(r.MissingInstaller ? "需在手机安装器" : "已发送到手机",
                      r.MissingInstaller ? "Installer missing" : "Sent to phone", Theme.Amber);
            AppendLog(r.Notice, Theme.Amber);
            if (r.MissingInstaller && !string.IsNullOrEmpty(option.Url))
                AppendLog(L("获取安装器：", "Get installer: ") + option.Url, Theme.Muted);
            if (!string.IsNullOrEmpty(r.LaunchOutput) &&
                (r.LaunchOutput.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 r.LaunchOutput.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0))
                AppendLog(L("打开安装器返回异常：", "Opening installer returned: ") +
                          Shared.Shorten(r.LaunchOutput, 160), Theme.Muted);
        }

        private void OnInstallDone(InstallRunResult r, string package)
        {
            if (IsDisposed) return;
            SetInstallBusy(false);

            if (r == null || !string.IsNullOrEmpty(r.InstallError))
            {
                SetStatus("安装失败", "Install failed", Theme.Red);
                string error = r == null ? "unknown" : r.InstallError;
                AppendLog(L("安装失败：", "Install failed: ") + Shared.Shorten(error, 180), Theme.Red);
                if (error.IndexOf("NO_MATCHING_ABIS", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    AppendLog(L("ABI 不兼容：安装包只包含 ARM 原生库，而当前设备是 x86/x86_64。请改用 ARM 模拟器、真机，或下载包含 x86_64 的安装包。",
                                "ABI mismatch: this package contains ARM native libraries, but the device is x86/x86_64. Use an ARM emulator, a physical phone, or a package with x86_64 libraries."),
                              Theme.Muted);
                }
                else
                {
                    AppendLog(L("请确认模拟器已启动、USB 调试已开启，或换一个设备后重试。",
                                "Check that the emulator is running, USB debugging is enabled, then retry."), Theme.Muted);
                }
                return;
            }

            SetStatus("已安装", "Installed", Theme.Green);
            AppendLog(L("安装完成。", "Installed successfully."), Theme.Green);
            if (!string.IsNullOrEmpty(package))
            {
                if (string.IsNullOrEmpty(r.LaunchOutput))
                    AppendLog(L("已安装，但无法确认应用是否启动。", "Installed, but launch was not confirmed."), Theme.Muted);
                else if (r.LaunchOutput.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         r.LaunchOutput.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0)
                    AppendLog(L("已安装，但自动启动返回异常：", "Installed, but launch returned an error: ") +
                              Shared.Shorten(r.LaunchOutput, 160), Theme.Muted);
                else
                    AppendLog(L("已启动应用。", "App launched."), Theme.Green);
            }
        }

        private void CancelInstall()
        {
            SetInstallBusy(false);
            SetStatus("就绪", "Ready", Theme.Green);
            AppendLog(L("已取消安装。", "Install canceled."), Theme.Muted);
        }

        private void HandOffToMyApp(string apk)
        {
            SetInstallBusy(false);
            AppendLog("", Theme.Muted);
            AppendLog(L("应用宝的 ADB 调试未开启，改为在应用宝中打开本地安装。",
                        "MyApp ADB debugging is off; opening MyApp's local install page."), Theme.Amber);

            bool started = false;
            string launcher = MyAppTool.FindLauncher();
            try
            {
                if (!string.IsNullOrEmpty(launcher))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(launcher);
                    psi.Arguments = "--from \"13\" --launch-proc-name \"AndrowsStore.exe\" --local-install \"" + apk + "\"";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    started = true;
                }
                else if (File.Exists(apk))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(apk);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    started = true;
                }
            }
            catch (Exception ex)
            {
                AppendLog(L("调用应用宝失败：", "Failed to call MyApp: ") + ex.Message, Theme.Red);
            }

            if (started)
            {
                SetStatus("已打开应用宝安装", "Opened in MyApp", Theme.Green);
                AppendLog(L("应用宝中已打开安装页：", "MyApp install page opened for: ") + Path.GetFileName(apk), Theme.Green);
                AppendLog(L("请在应用宝窗口点「安装」；装好后它会自动打开应用。",
                            "Click \"Install\" in the MyApp window; it will open the app when done."), Theme.Muted);
                AppendLog(L("想要静默安装：应用宝 → 设置 → 性能，连续点击「性能」7 次，勾选「开启开发者模式」并保存。",
                            "For silent installs: MyApp → Settings → Performance, click \"Performance\" seven times, enable Developer mode, save."), Theme.Muted);
                return;
            }

            FinishInstall(L("应用宝已安装，但没有找到它的安装入口。请在应用宝 设置 → 性能 连续点击「性能」7 次，勾选「开启开发者模式」并保存，然后重试；或改用 ApkStart。",
                            "MyApp is installed but its installer entry was not found. In MyApp: Settings → Performance, click \"Performance\" seven times, enable Developer mode, save, then retry; or use ApkStart."));
        }

        private void FinishInstall(string message)
        {
            SetInstallBusy(false);
            SetStatus("安装未完成", "Not installed", Theme.Amber);
            if (!string.IsNullOrEmpty(message))
            {
                AppendLog(message, Theme.Muted);
                MessageBox.Show(this, message, "APK Predator",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1048576L) return (bytes / 1048576.0).ToString("0.0") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
        }

        private void StopRun()
        {
            stopRequested = true;
            int cleared = jobQueue.Count;
            if (cleared > 0)
            {
                jobQueue.Clear();
                UpdateQueueLabel();
                AppendLog(L("已清空队列（" + cleared + " 个任务）。",
                            "Queue cleared (" + cleared + " jobs)."), Theme.Muted);
            }

            if (current != null)
            {
                try
                {
                    current.Kill();
                    AppendLog(L("已请求停止。", "Stop requested."), Theme.Amber);
                }
                catch (Exception ex)
                {
                    AppendLog(L("停止失败：", "Stop failed: ") + ex.Message, Theme.Red);
                }
                return;
            }
            if (directCts != null)
            {
                try
                {
                    directCts.Cancel();
                    AppendLog(L("已请求停止。", "Stop requested."), Theme.Amber);
                }
                catch (Exception ex)
                {
                    AppendLog(L("停止失败：", "Stop failed: ") + ex.Message, Theme.Red);
                }
                return;
            }
            if (cleared > 0)
            {
                SetRunning(false);
                SetStatus("已停止", "Stopped", Theme.Amber);
            }
            UpdateQueueLabel();
        }

        private void SetRunning(bool value)
        {
            running = value;
            bool ready = apkeepPath != null;
            startBtn.Enabled = ready;
            listBtn.Enabled = ready;
            searchBtn.Enabled = true;
            browseBtn.Enabled = true;
            pkgField.Input.Enabled = true;
            outField.Input.Enabled = true;
            stopBtn.Enabled = value || jobQueue.Count > 0;
            startBtn.Text = value ? L("加入队列", "Queue") : L("开始下载", "Start Download");

            if (value)
            {
                bar.SetIndeterminate();
                SetStatus("正在下载…", "Downloading…", Theme.Amber);
            }
            else
            {
                bar.StopAnim();
                if (jobQueue.Count == 0) SetStatus("就绪", "Ready", Theme.Green);
            }
        }

        private void Finish(int code)
        {
            DownloadJob job = activeJob;
            current = null;
            SetRunning(false);

            if (stopRequested)
            {
                SetStatus("已停止", "Stopped", Theme.Amber);
                AppendLog(L("任务已停止。", "Task stopped."), Theme.Amber);
                CompleteActiveJob();
                return;
            }

            if (code == 0)
            {
                string dir = job == null ? outField.Value.Trim() : job.OutDir;
                FileInfo saved = NewestPackage(dir);
                if (saved == null)
                {
                    // apkeep 对不可用的版本可能静默退出 0 且不产出文件
                    AppendLog(L("来源报告成功，但没有生成本地安装包。",
                                "Source reported success but produced no package file."), Theme.Red);
                    if (RetryOrFallback(job)) return;
                    SetStatus("失败", "Failed", Theme.Red);
                    AppendLog(L("安装包不可用，本次下载已中止。", "Package unusable; download aborted."), Theme.Muted);
                    CompleteActiveJob();
                    return;
                }
                if (!Shared.IsValidArchive(saved.FullName))
                {
                    if (RecoverBrokenPackage(job, saved)) return;
                    SetStatus("失败", "Failed", Theme.Red);
                    AppendLog(L("安装包不可用，本次下载已中止。", "Package unusable; download aborted."), Theme.Muted);
                    CompleteActiveJob();
                    return;
                }
                SetStatus("完成", "Done", Theme.Green);
                AppendLog(L("下载完成。", "Download finished."), Theme.Green);
                openBtn.Enabled = true;
                ReportSavedFiles(dir);
            }
            else
            {
                // APKPure 接口偶发返回中断的响应，表现为 apkeep 非零退出；先自动重试一次
                if (job != null && !job.IsDirect && job.Retries == 0)
                {
                    job.Retries = 1;
                    AppendLog(L("来源返回异常（退出码 " + code + "），正在自动重试一次…",
                                "Source failed (exit code " + code + "); retrying once…"), Theme.Amber);
                    StartJob(job);
                    return;
                }
                SetStatus("失败", "Failed", Theme.Red);
                AppendLog(L("任务失败（退出码 " + code + "）。", "Failed (exit code " + code + ")."), Theme.Red);
                if (job != null && !job.IsDirect && job.Version.Length == 0 && FallbackToDirect(job)) return;
                AppendLog(L("重试与备用源都没能拿到可用的安装包，请稍后再试或换一个应用。",
                            "Retry and fallback both failed; try again later or use another app."), Theme.Muted);
            }
            CompleteActiveJob();
        }

        private void SetStatus(string zh, string en, Color dot)
        {
            statusZhText = zh;
            statusEnText = en;
            if (dot == Theme.Red) statusKind = 2;
            else if (dot == Theme.Amber) statusKind = 1;
            else if (dot == Theme.Muted) statusKind = 3;
            else statusKind = 0;
            if (statusDot != null) statusDot.ForeColor = StatusToneColor();
            statusLabel.Text = zhLang ? zh : en;
            FitStatusPill();
        }

        private void FitStatusPill()
        {
            if (statusPill == null || statusLabel == null) return;
            int w = statusLabel.PreferredWidth + 46;
            if (w < 110) w = 110;
            statusPill.Width = w;
            if (srcMeta != null)
            {
                srcMeta.Location = new Point(statusPill.Right + 16, 7);
            }
            if (queueLabel != null && queueLabel.Visible && srcMeta != null)
            {
                queueLabel.Location = new Point(srcMeta.Right + 14, 7);
            }
        }

        private void ClearInstallTarget()
        {
            lastApkPath = "";
            lastApkPackage = "";
            if (installBtn != null) installBtn.Enabled = false;
        }

        private FileInfo NewestPackage(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) dir = outField.Value.Trim();
                if (!Directory.Exists(dir)) return null;
                DateTime since = lastStart.AddSeconds(-3);
                FileInfo best = null;
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles())
                {
                    if (!Shared.IsPackageFile(f.Name)) continue;
                    if (f.LastWriteTime < since) continue;
                    if (best == null || f.LastWriteTime >= best.LastWriteTime) best = f;
                }
                return best;
            }
            catch { return null; }
        }

        /// <summary>安装包校验失败：删掉坏文件，先同源重试，再自动切换到可用的直链源。</summary>
        private bool RecoverBrokenPackage(DownloadJob job, FileInfo file)
        {
            string name = file == null ? "" : file.Name;
            if (file != null)
            {
                try { File.Delete(file.FullName); } catch { }
            }
            AppendLog(L("安装包不完整（ZIP 结构校验失败），已删除：" + name,
                        "Package incomplete (archive check failed), removed: " + name), Theme.Red);
            return RetryOrFallback(job);
        }

        /// <summary>没拿到可用安装包时的统一去向：同源重试一次，仍不行再切到直链源。</summary>
        private bool RetryOrFallback(DownloadJob job)
        {
            if (job == null) return false;

            if (job.Retries == 0)
            {
                job.Retries = 1;
                AppendLog(L("正在用同一来源重试一次…", "Retrying with the same source…"), Theme.Amber);
                StartJob(job);
                return true;
            }

            // 指定了版本时换源会下成最新版，宁可不换
            if (!job.IsDirect && job.Version.Length > 0)
            {
                AppendLog(L("指定版本在当前来源仍不可用，请换一个版本或改用别的来源。",
                            "The pinned version is still unavailable here; pick another version or source."), Theme.Muted);
                return false;
            }
            return FallbackToDirect(job);
        }

        /// <summary>按「自定义源 → 应用宝 → 豌豆荚 → F-Droid → Aptoide」的顺序换源，国内源在前。</summary>
        private bool FallbackToDirect(DownloadJob job)
        {
            if (job == null) return false;

            List<CustomSource> customs = CustomSources.Load();
            CustomSource custom = null;
            string source;
            string label;

            if (job.CustomIndex < customs.Count)
            {
                custom = customs[job.CustomIndex];
                job.CustomIndex++;
                source = "custom";
                label = custom.Name;
            }
            else if (!job.TriedMyApp)
            {
                job.TriedMyApp = true;
                source = "myapp";
                label = L("应用宝", "Tencent MyApp");
            }
            else if (!job.TriedWandoujia)
            {
                job.TriedWandoujia = true;
                source = "wandoujia";
                label = L("豌豆荚", "Wandoujia");
            }
            else if (!job.TriedFdroid)
            {
                job.TriedFdroid = true;
                source = "fdroid";
                label = L("F-Droid（清华镜像）", "F-Droid (TUNA mirror)");
            }
            else if (!job.TriedAptoide)
            {
                job.TriedAptoide = true;
                source = "aptoide";
                label = "Aptoide";
            }
            else
            {
                return false;
            }

            AppendLog(L("正在改用 " + label + " 直链重下最新版…",
                        "Switching to " + label + " direct link (latest)…"), Theme.Amber);
            SetStatus("正在切换下载源…", "Switching source…", Theme.Amber);
            SetRunning(true);

            string appId = job.AppId;
            string wanted = job.Version;
            Task.Run(delegate
            {
                string url = "";
                string name = "";
                string version = "";
                long size = 0;
                string reason = "";
                try
                {
                    if (source == "custom")
                    {
                        CustomSourceInfo info = CustomSources.Fetch(custom, appId, wanted);
                        if (info.Ok) { url = info.Url; name = info.Name; version = info.Version; size = info.Size; }
                        else reason = info.Error;
                    }
                    else if (source == "myapp")
                    {
                        YybInfo info = YybSource.Fetch(appId);
                        if (info.Ok) { url = info.Url; name = info.Name; version = info.Version; size = info.Size; }
                        else reason = info.Error;
                    }
                    else if (source == "wandoujia")
                    {
                        WandoujiaInfo info = WandoujiaSource.Fetch(appId);
                        if (info.Ok) { url = info.Url; name = info.Name; version = info.Version; size = info.Size; }
                        else reason = info.Error;
                    }
                    else if (source == "fdroid")
                    {
                        FdroidInfo info = FdroidSource.Fetch(appId);
                        if (info.Ok) { url = info.Url; name = info.Name; version = info.Version; size = info.Size; }
                        else reason = info.Error;
                    }
                    else
                    {
                        AptoideInfo info = AptoideSource.Fetch(appId);
                        if (info.Ok) { url = info.Url; name = info.Name; version = info.Version; size = info.Size; }
                    }
                }
                catch (Exception ex)
                {
                    reason = Shared.Shorten(ex.Message, 70);
                }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || stopRequested)
                        {
                            SetRunning(false);
                            CompleteActiveJob();
                            return;
                        }
                        if (url.Length == 0)
                        {
                            string detail = reason.Length > 0 ? " (" + reason + ")" : "";
                            AppendLog(label + L(" 没有返回可用的直链。", " returned no usable direct link.")
                                      + detail, Theme.Red);
                            if (FallbackToDirect(job)) return;
                            SetStatus("失败", "Failed", Theme.Red);
                            AppendLog(L("所有来源都拿不到可用的安装包，请稍后重试、换一个应用，或在「下载源」里换一个源。",
                                        "No source returned a usable package; retry later, try another app, or edit sources."),
                                      Theme.Muted);
                            SetRunning(false);
                            CompleteActiveJob();
                            return;
                        }
                        job.IsDirect = true;
                        job.AppName = name.Length > 0 ? name : job.AppId;
                        job.Version = version;
                        job.Url = url;
                        job.Size = size;
                        job.SourceLabel = label;
                        StartJob(job);
                    }));
                }
                catch { }
            });
            return true;
        }

        private void ReportSavedFiles(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) dir = outField.Value.Trim();
                if (!Directory.Exists(dir)) return;
                DownloadJob job = activeJob;
                DateTime since = lastStart.AddSeconds(-3);
                FileInfo[] files = new DirectoryInfo(dir).GetFiles();
                FileInfo installFile = null;
                for (int i = 0; i < files.Length; i++)
                {
                    if (!Shared.IsPackageFile(files[i].Name)) continue;
                    if (files[i].LastWriteTime < since) continue;
                    AppendLog(L("已保存：", "Saved: ") + files[i].Name + "  (" +
                        (files[i].Length / 1048576.0).ToString("0.0") + " MB)", Theme.Green);
                    bool valid = Shared.IsValidArchive(files[i].FullName);
                    if (!valid)
                    {
                        AppendLog(L("警告：该文件可能下载不完整（压缩包结构异常），建议重试或更换下载源。",
                                    "Warning: this file may be incomplete (invalid archive). Retry or switch source."),
                                  Theme.Red);
                    }
                    if (valid)
                    {
                        if (installFile == null || files[i].Length > installFile.Length)
                            installFile = files[i];
                    }
                }

                if (installFile != null)
                {
                    lastApkPath = installFile.FullName;
                    lastApkPackage = job == null ? "" : job.AppId;
                    if (installBtn != null) installBtn.Enabled = !installing;
                    AppendLog(L("可安装（点击“安装”选择安装器）：", "Ready to install (click Install to choose an installer): ") +
                              installFile.Name, Theme.Muted);
                }
            }
            catch { }
        }

        private static LogTone ToneFor(Color color)
        {
            if (color == Theme.Red) return LogTone.Red;
            if (color == Theme.Amber) return LogTone.Amber;
            if (color == Theme.Muted) return LogTone.Muted;
            if (color == Theme.Green) return LogTone.Green;
            return LogTone.Normal;
        }

        private static Color ToneColor(LogTone tone)
        {
            if (tone == LogTone.Red) return Theme.Red;
            if (tone == LogTone.Amber) return Theme.Amber;
            if (tone == LogTone.Muted) return Theme.Muted;
            if (tone == LogTone.Green) return Theme.Green;
            return Theme.LogText;
        }

        private void AppendLogLine(LogLine entry)
        {
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionColor = Theme.Alpha(110);
            logBox.AppendText("[" + entry.Stamp + "] ");
            logBox.SelectionColor = ToneColor(entry.Tone);
            logBox.AppendText(entry.Text + Environment.NewLine);
            logBox.SelectionColor = logBox.ForeColor;
        }

        private void RebuildLog()
        {
            if (logBox == null) return;
            logBox.Clear();
            for (int i = 0; i < logLines.Count; i++)
                AppendLogLine(logLines[i]);
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionLength = 0;
            if (logBox.TextLength > 0) logBox.ScrollToCaret();
            if (logPlaceholder != null)
                logPlaceholder.Visible = logBox.TextLength == 0;
        }

        private void AppendLog(string text, Color color)
        {
            if (logBox == null) return;
            if (logBox.InvokeRequired)
            {
                try { logBox.BeginInvoke(new Action<string, Color>(AppendLog), text, color); }
                catch { }
                return;
            }
            LogLine entry = new LogLine();
            entry.Stamp = DateTime.Now.ToString("HH:mm:ss");
            entry.Text = text ?? "";
            entry.Tone = ToneFor(color);
            logLines.Add(entry);
            AppendLogLine(entry);
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionLength = 0;
            logBox.ScrollToCaret();
            if (logPlaceholder != null && logBox.TextLength > 0) logPlaceholder.Visible = false;
        }

        private void ClearLog()
        {
            if (logBox == null) return;
            logLines.Clear();
            logBox.Clear();
            if (logPlaceholder != null)
            {
                logPlaceholder.Text = L("R E A D Y   ·   等待任务", "R E A D Y   ·   waiting for a task");
                logPlaceholder.Visible = true;
                logPlaceholder.BringToFront();
            }
        }

        private void CopyLog()
        {
            if (logBox == null || logBox.TextLength == 0) return;
            try
            {
                Clipboard.SetText(logBox.Text);
                AppendLog(L("日志已复制到剪贴板。", "Log copied to clipboard."), Theme.Green);
            }
            catch { }
        }

        private void LoadWindowState()
        {
            try
            {
                string v = ReadConfig("window.txt");
                if (v.Length == 0) return;
                if (v == "max")
                {
                    MaximizedBounds = Screen.FromControl(this).WorkingArea;
                    WindowState = FormWindowState.Maximized;
                    return;
                }
                string[] parts = v.Split('x');
                int w;
                int h;
                if (parts.Length == 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h))
                {
                    Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                    if (w >= MinimumSize.Width && h >= MinimumSize.Height &&
                        w <= wa.Width && h <= wa.Height)
                    {
                        ClientSize = new Size(w, h);
                    }
                }
            }
            catch { }
        }

        private void SaveWindowState()
        {
            try
            {
                string v = WindowState == FormWindowState.Maximized
                    ? "max"
                    : (ClientSize.Width + "x" + ClientSize.Height);
                WriteConfig("window.txt", v);
            }
            catch { }
        }

        /// <summary>无边框窗体的缩放热区判断：返回 WM_NCHITTEST 的命中码，0 表示不在边缘。</summary>
        private static int ResizeHitTest(Point p, Size client, int band)
        {
            bool l = p.X <= band;
            bool r = p.X >= client.Width - band;
            bool t = p.Y <= band;
            bool bt = p.Y >= client.Height - band;
            if (t && l) return 13;
            if (t && r) return 14;
            if (bt && l) return 16;
            if (bt && r) return 17;
            if (l) return 10;
            if (r) return 11;
            if (t) return 12;
            if (bt) return 15;
            return 0;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || WindowState != FormWindowState.Normal) return;
            int ht = ResizeHitTest(new Point(e.X, e.Y), ClientSize, 5);
            if (ht == 0) return;
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(Handle, 0xA1, (IntPtr)ht, IntPtr.Zero);
        }

        internal void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                MaximizedBounds = Screen.FromControl(this).WorkingArea;
                WindowState = FormWindowState.Maximized;
            }
            if (chromeMax != null)
            {
                chromeMax.Maxed = WindowState == FormWindowState.Maximized;
                chromeMax.Invalidate();
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == 0x112 && (m.WParam.ToInt32() & 0xFFF0) == 0xF030)
            {
                if (WindowState != FormWindowState.Maximized) ToggleMaximize();
                return;
            }
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                {
                    int lp = m.LParam.ToInt32();
                    Point p = PointToClient(new Point(
                        (short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    int ht = ResizeHitTest(p, ClientSize, 6);
                    if (ht != 0) m.Result = (IntPtr)ht;
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (liveTimer != null) liveTimer.Stop();
            if (apkProgressTimer != null) apkProgressTimer.Stop();
            SaveOutDir();
            SaveWindowState();
            if (running && (current != null || directCts != null))
            {
                DialogResult r = MessageBox.Show(this,
                    L("任务正在进行，确定要退出吗？", "A task is running. Exit anyway?"),
                    "APK Predator", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                if (current != null) { try { current.Kill(); } catch { } }
                if (directCts != null) { try { directCts.Cancel(); } catch { } }
            }
            base.OnFormClosing(e);
        }
    }
}