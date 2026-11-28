using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace UnifiedLabels
{
    /// <summary>
    /// 起動時に GitHub Releases の最新版を確かめ、新しければ確認ダイアログを出して exe を差し替える。
    /// 通信エラーは黙って無視し、起動や操作を止めない。
    /// </summary>
    static class AutoUpdater
    {
        const string Repo = "afm11o77u-png/togo-name-label";
        const string LatestUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        // GitHub のアセット名は日本語が保たれない場合があるため、公開時は英字名で載せる。
        const string PreferredAssetName = "togo-name-label.exe";
        const string UserAgent = "togo-name-label-updater";
        const string DialogTitle = "統合ネームラベルの更新";
        static bool started;

        /// <summary>ビルド時に刻んだ版（例 2026.1128.1746）。刻んでいないビルド（0.0.x）は null。</summary>
        public static Version CurrentVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v == null || v.Major == 0) return null;
                return Normalize(v);
            }
        }

        /// <summary>タイトルバー用の短い版表示。刻んでいないビルドは空。</summary>
        public static string CurrentLabel
        {
            get { Version v = CurrentVersion; return v == null ? "" : "v" + v.ToString(3); }
        }

        static Version Normalize(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

        public static void StartCheck(Form owner)
        {
            if (started) return;
            started = true;
            Version current = CurrentVersion;
            if (current == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string tag, url;
                    if (!QueryLatest(out tag, out url)) return;
                    Version latest;
                    if (!Version.TryParse(tag.Trim().TrimStart('v', 'V'), out latest)) return;
                    latest = Normalize(latest);
                    if (latest <= current) return;
                    owner.BeginInvoke(new Action(delegate { Prompt(owner, current, latest, url); }));
                }
                catch { /* ネットワーク未接続・API 制限などは何も出さず無視 */ }
            });
        }

        static void PrepareNetwork()
        {
            // .NET Framework 4.8 でも既定で TLS 1.2 が有効とは限らないため明示する
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        }

        static HttpWebRequest CreateRequest(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent;
            req.Accept = "application/vnd.github+json";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            return req;
        }

        static bool QueryLatest(out string tag, out string assetUrl)
        {
            tag = null; assetUrl = null;
            PrepareNetwork();
            string json;
            using (WebResponse res = CreateRequest(LatestUrl, 8000).GetResponse())
            using (StreamReader reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                json = reader.ReadToEnd();
            IDictionary root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary;
            if (root == null || !root.Contains("tag_name")) return false;
            tag = Convert.ToString(root["tag_name"]);
            IEnumerable assets = root.Contains("assets") ? root["assets"] as IEnumerable : null;
            if (assets == null) return false;
            string fallback = null;
            foreach (object o in assets)
            {
                IDictionary a = o as IDictionary;
                if (a == null || !a.Contains("name") || !a.Contains("browser_download_url")) continue;
                string name = Convert.ToString(a["name"]);
                string url = Convert.ToString(a["browser_download_url"]);
                if (string.Equals(name, PreferredAssetName, StringComparison.OrdinalIgnoreCase)) { assetUrl = url; break; }
                if (fallback == null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) fallback = url;
            }
            if (assetUrl == null) assetUrl = fallback;
            return !string.IsNullOrEmpty(tag) && !string.IsNullOrEmpty(assetUrl);
        }

        static void Prompt(Form owner, Version current, Version latest, string url)
        {
            string message = "新しい版があります（v" + current.ToString(3) + "→v" + latest.ToString(3) + "）。更新しますか？";
            if (MessageBox.Show(owner, message, DialogTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string exe = Application.ExecutablePath;
            string dir = Path.GetDirectoryName(exe);
            if (!IsWritable(dir))
            {
                MessageBox.Show(owner,
                    "この exe があるフォルダーに書き込めないため、自動で更新できません。\r\n\r\n" + dir +
                    "\r\n\r\nデスクトップなど書き込めるフォルダーへ exe を移してから開き直すか、管理者に新しい exe の配置を頼んでください。",
                    DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string temp = exe + ".new";
            Form wait = CreateWaitForm();
            owner.Enabled = false;
            wait.Show(owner);
            wait.Refresh();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                try { Download(url, temp, latest); }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    owner.BeginInvoke(new Action(delegate
                    {
                        wait.Close();
                        owner.Enabled = true;
                        if (error != null)
                        {
                            TryDelete(temp);
                            MessageBox.Show(owner, "新しい版をダウンロードできませんでした。\r\nいまの版のまま使えます。\r\n\r\n" + error,
                                DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        Apply(owner, exe, temp);
                    }));
                }
                catch { TryDelete(temp); }
            });
        }

        static Form CreateWaitForm()
        {
            Form f = new Form();
            f.Text = DialogTitle;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.ControlBox = false; f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
            f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(320, 70);
            Label l = new Label();
            l.Text = "新しい版をダウンロードしています…\r\nしばらくお待ちください。";
            l.AutoSize = false; l.TextAlign = ContentAlignment.MiddleCenter; l.Dock = DockStyle.Fill;
            f.Controls.Add(l);
            return f;
        }

        static bool IsWritable(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        static void Download(string url, string temp, Version expected)
        {
            PrepareNetwork();
            TryDelete(temp);
            using (WebResponse res = CreateRequest(url, 30000).GetResponse())
            using (Stream input = res.GetResponseStream())
            using (FileStream output = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                byte[] buffer = new byte[81920];
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, n);
            }
            FileInfo info = new FileInfo(temp);
            if (info.Length < 100 * 1024) throw new Exception("ダウンロードしたファイルが小さすぎます。");
            using (FileStream fs = File.OpenRead(temp))
                if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z') throw new Exception("ダウンロードしたファイルが exe ではありません。");
            Version got = Normalize(AssemblyName.GetAssemblyName(temp).Version);
            if (got != expected) throw new Exception("ダウンロードした exe の版（v" + got.ToString(3) + "）が公開された版（v" + expected.ToString(3) + "）と違います。");
        }

        static void Apply(Form owner, string exe, string temp)
        {
            string dir = Path.GetDirectoryName(exe);
            try
            {
                // 更新.bat と同じ形式で、いまの exe を バックアップ フォルダーへ日時付きで控える
                string backupDir = Path.Combine(dir, "バックアップ");
                Directory.CreateDirectory(backupDir);
                string backup = Path.Combine(backupDir, "統合ネームラベル_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".exe");
                File.Copy(exe, backup, false);
            }
            catch (Exception ex)
            {
                TryDelete(temp);
                MessageBox.Show(owner, "いまの exe のバックアップを作れなかったため、更新を中止しました。\r\n\r\n" + ex.Message,
                    DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                string script = Path.Combine(Path.GetTempPath(), "togo-name-label-update-" + Guid.NewGuid().ToString("N") + ".ps1");
                File.WriteAllText(script, BuildHelperScript(Process.GetCurrentProcess().Id, exe, temp), new UTF8Encoding(true));
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                TryDelete(temp);
                MessageBox.Show(owner, "更新の準備に失敗しました。いまの版のまま使えます。\r\n\r\n" + ex.Message,
                    DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // ここで終了すると、ヘルパーが終了を待って exe を差し替え、再起動する
            Application.Exit();
        }

        static string PsQuote(string s) { return "'" + s.Replace("'", "''") + "'"; }

        static string BuildHelperScript(int processId, string exe, string temp)
        {
            string[] lines = new string[]
            {
                "$ErrorActionPreference = 'Stop'",
                "$procId = " + processId,
                "$exe = " + PsQuote(exe),
                "$new = " + PsQuote(temp),
                "try { Wait-Process -Id $procId -Timeout 60 -ErrorAction SilentlyContinue } catch { }",
                "$done = $false",
                "for ($i = 0; $i -lt 60 -and -not $done; $i++) {",
                "  try { Move-Item -LiteralPath $new -Destination $exe -Force; $done = $true } catch { Start-Sleep -Milliseconds 500 }",
                "}",
                "if (-not $done) {",
                "  Add-Type -AssemblyName System.Windows.Forms",
                "  [System.Windows.Forms.MessageBox]::Show('新しい版へ置き換えられませんでした。いまの版を開き直します。', '統合ネームラベルの更新') | Out-Null",
                "  Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue",
                "}",
                "Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe)",
                "Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue"
            };
            return string.Join("\r\n", lines) + "\r\n";
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
