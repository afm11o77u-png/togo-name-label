using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace UnifiedLabels
{
    public sealed class NameSourceFetchResult
    {
        public bool Success;
        public bool FromCache;
        public bool NotModified;
        public bool Unauthorized;
        public string Json = "";
        public string ETag = "";
        public string Revision = "";
        public string GeneratedAt = "";
        public DateTimeOffset? FetchedAt;
        public string ErrorMessage = "";
    }

    /// <summary>
    /// 指示書デスク API（/api/name-source/v1/rows）からのラベル定義取得、
    /// 社内CA証明書によるTLS検証、DPAPI暗号化によるAPIキー保存、ローカルキャッシュを担当する。
    /// </summary>
    public static class NameSourceClient
    {
        public const string EndpointUrl = "https://192.168.30.140:8765/api/name-source/v1/rows";
        const string TargetHost = "192.168.30.140";
        const int TargetPort = 8765;
        const string CaResourceName = "UnifiedLabels.internal-ca.cer";
        const int TimeoutMs = 10000;

        static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("UnifiedNameLabels.NameSourceApiKey.v1");
        static readonly object TlsLock = new object();
        static bool tlsInitialized;
        static X509Certificate2 internalCaCert;

        public static string AppDataDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "UnifiedNameLabels");
            }
        }

        static string ApiKeyPath { get { return Path.Combine(AppDataDirectory, "api-key.dat"); } }
        static string CacheJsonPath { get { return Path.Combine(AppDataDirectory, "name-source-cache.json"); } }
        static string CacheMetaPath { get { return Path.Combine(AppDataDirectory, "name-source-meta.json"); } }

        // ===== TLS 1.2 + 社内CA証明書検証 =====
        public static void EnsureTlsConfigured()
        {
            lock (TlsLock)
            {
                if (tlsInitialized) return;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                internalCaCert = LoadEmbeddedCaCertificate();
                ServicePointManager.ServerCertificateValidationCallback = ValidateServerCertificate;
                tlsInitialized = true;
            }
        }

        static X509Certificate2 LoadEmbeddedCaCertificate()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(CaResourceName))
            {
                if (stream == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return new X509Certificate2(ms.ToArray());
                }
            }
        }

        static bool ValidateServerCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors)
        {
            HttpWebRequest req = sender as HttpWebRequest;
            bool isTarget = req != null
                && req.RequestUri != null
                && string.Equals(req.RequestUri.Host, TargetHost, StringComparison.OrdinalIgnoreCase)
                && req.RequestUri.Port == TargetPort;

            // 対象ホスト以外は OS 標準の検証結果のみ許可
            if (!isTarget) return sslPolicyErrors == SslPolicyErrors.None;

            if (certificate == null || internalCaCert == null) return false;
            if ((sslPolicyErrors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0) return false;
            if ((sslPolicyErrors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0) return false;

            X509Certificate2 serverCert = certificate as X509Certificate2 ?? new X509Certificate2(certificate);
            using (X509Chain customChain = new X509Chain())
            {
                customChain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                customChain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
                customChain.ChainPolicy.ExtraStore.Add(internalCaCert);
                if (!customChain.Build(serverCert)) return false;
                if (customChain.ChainElements.Count == 0) return false;

                X509Certificate2 root = customChain.ChainElements[customChain.ChainElements.Count - 1].Certificate;
                if (root == null) return false;
                return string.Equals(root.Thumbprint, internalCaCert.Thumbprint, StringComparison.OrdinalIgnoreCase);
            }
        }

        // ===== APIキー管理（DPAPI暗号化） =====
        public static string LoadApiKey()
        {
            try
            {
                if (!File.Exists(ApiKeyPath)) return "";
                string raw = File.ReadAllText(ApiKeyPath, Encoding.UTF8).Trim();
                if (string.IsNullOrEmpty(raw)) return "";
                byte[] encrypted = Convert.FromBase64String(raw);
                byte[] plain = ProtectedData.Unprotect(encrypted, DpapiEntropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain).Trim();
            }
            catch
            {
                return "";
            }
        }

        public static void SaveApiKey(string apiKey)
        {
            string trimmed = (apiKey ?? "").Trim();
            Directory.CreateDirectory(AppDataDirectory);
            if (trimmed.Length == 0)
            {
                if (File.Exists(ApiKeyPath)) File.Delete(ApiKeyPath);
                return;
            }
            byte[] plain = Encoding.UTF8.GetBytes(trimmed);
            byte[] encrypted = ProtectedData.Protect(plain, DpapiEntropy, DataProtectionScope.CurrentUser);
            AtomicWriteText(ApiKeyPath, Convert.ToBase64String(encrypted));
        }

        public static bool HasApiKey()
        {
            return !string.IsNullOrEmpty(LoadApiKey());
        }

        public static bool PromptApiKey(IWin32Window owner, bool isInitial, out string apiKey)
        {
            apiKey = null;
            using (Form dlg = new Form())
            {
                dlg.Text = isInitial ? "APIキーの初期設定" : "APIキーの変更";
                dlg.Font = new Font("Yu Gothic UI", 9.5f);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.ClientSize = new Size(460, 175);

                Label msg = new Label
                {
                    Text = isInitial
                        ? "指示書デスクからラベル定義を取得するための APIキーを入力してください。\r\n（端末の %APPDATA% に暗号化して保存されます）"
                        : "新しい APIキーを入力してください。\r\n（端末の %APPDATA% に暗号化して保存されます）",
                    Left = 16, Top = 14, Width = 428, Height = 44
                };
                Label caption = new Label { Text = "APIキー", Left = 16, Top = 64, Width = 80, Height = 20 };
                TextBox box = new TextBox
                {
                    Left = 16, Top = 86, Width = 428, Height = 26,
                    UseSystemPasswordChar = true,
                    ImeMode = ImeMode.Disable
                };
                CheckBox show = new CheckBox { Text = "入力内容を表示する", Left = 16, Top = 116, Width = 180, Height = 22 };
                show.CheckedChanged += delegate { box.UseSystemPasswordChar = !show.Checked; };

                Button ok = new Button { Text = "保存", Left = 268, Top = 132, Width = 84, Height = 30 };
                Button cancel = new Button { Text = "キャンセル", Left = 360, Top = 132, Width = 84, Height = 30, DialogResult = DialogResult.Cancel };
                ok.Click += delegate
                {
                    if (string.IsNullOrWhiteSpace(box.Text))
                    {
                        MessageBox.Show(dlg, "APIキーを入力してください。", dlg.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        box.Focus();
                        return;
                    }
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                dlg.Controls.AddRange(new Control[] { msg, caption, box, show, ok, cancel });
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                if (dlg.ShowDialog(owner) == DialogResult.OK)
                {
                    apiKey = box.Text.Trim();
                    return true;
                }
                return false;
            }
        }

        // ===== キャッシュ管理 =====
        sealed class CacheMeta
        {
            public string ETag = "";
            public string FetchedAt = "";
            public string Revision = "";
            public string GeneratedAt = "";
        }

        static CacheMeta LoadCacheMeta()
        {
            var meta = new CacheMeta();
            try
            {
                if (!File.Exists(CacheMetaPath)) return meta;
                string raw = File.ReadAllText(CacheMetaPath, Encoding.UTF8);
                IDictionary d = new JavaScriptSerializer().DeserializeObject(raw) as IDictionary;
                if (d == null) return meta;
                meta.ETag = Str(d, "etag");
                meta.FetchedAt = Str(d, "fetchedAt");
                meta.Revision = Str(d, "revision");
                meta.GeneratedAt = Str(d, "generatedAt");
            }
            catch { }
            return meta;
        }

        static void SaveCache(string json, CacheMeta meta)
        {
            Directory.CreateDirectory(AppDataDirectory);
            if (json != null) AtomicWriteText(CacheJsonPath, json);
            var dict = new Dictionary<string, object>
            {
                { "etag", meta.ETag ?? "" },
                { "fetchedAt", meta.FetchedAt ?? "" },
                { "revision", meta.Revision ?? "" },
                { "generatedAt", meta.GeneratedAt ?? "" },
            };
            AtomicWriteText(CacheMetaPath, new JavaScriptSerializer().Serialize(dict));
        }

        public static bool TryLoadCache(out NameSourceFetchResult result)
        {
            result = new NameSourceFetchResult();
            try
            {
                if (!File.Exists(CacheJsonPath)) return false;
                string json = File.ReadAllText(CacheJsonPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return false;
                CacheMeta meta = LoadCacheMeta();
                result.Success = true;
                result.FromCache = true;
                result.Json = json;
                result.ETag = meta.ETag;
                result.Revision = meta.Revision;
                result.GeneratedAt = meta.GeneratedAt;
                result.FetchedAt = ParseDate(meta.FetchedAt);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ===== API 取得（ETag / 304 / キャッシュフォールバック） =====
        public static NameSourceFetchResult Fetch(string apiKey)
        {
            EnsureTlsConfigured();
            CacheMeta meta = LoadCacheMeta();
            bool hasCacheFile = File.Exists(CacheJsonPath);

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                NameSourceFetchResult cached;
                if (TryLoadCache(out cached))
                {
                    cached.ErrorMessage = "APIキーが未設定のため、保存済みキャッシュを使用しています。";
                    return cached;
                }
                return new NameSourceFetchResult
                {
                    Success = false,
                    Unauthorized = true,
                    ErrorMessage = "APIキーが設定されていません。「APIキー変更」から設定してください。"
                };
            }

            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(EndpointUrl);
                req.Method = "GET";
                req.Timeout = TimeoutMs;
                req.ReadWriteTimeout = TimeoutMs;
                req.Accept = "application/json";
                req.Headers[HttpRequestHeader.Authorization] = "Bearer " + apiKey.Trim();
                if (hasCacheFile && !string.IsNullOrEmpty(meta.ETag))
                    req.Headers[HttpRequestHeader.IfNoneMatch] = meta.ETag;

                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                {
                    string json = reader.ReadToEnd();
                    string etag = res.Headers[HttpResponseHeader.ETag] ?? "";
                    DateTimeOffset now = DateTimeOffset.Now;

                    string revision = "", generatedAt = "";
                    TryExtractTopMeta(json, out revision, out generatedAt);

                    CacheMeta nextMeta = new CacheMeta
                    {
                        ETag = etag,
                        FetchedAt = now.ToString("yyyy-MM-dd'T'HH:mm:sszzz"),
                        Revision = revision,
                        GeneratedAt = generatedAt
                    };
                    SaveCache(json, nextMeta);

                    return new NameSourceFetchResult
                    {
                        Success = true,
                        FromCache = false,
                        NotModified = false,
                        Json = json,
                        ETag = etag,
                        Revision = revision,
                        GeneratedAt = generatedAt,
                        FetchedAt = now
                    };
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse httpRes = ex.Response as HttpWebResponse;
                if (httpRes != null)
                {
                    if (httpRes.StatusCode == HttpStatusCode.NotModified && hasCacheFile)
                    {
                        DateTimeOffset now = DateTimeOffset.Now;
                        string newEtag = httpRes.Headers[HttpResponseHeader.ETag];
                        if (!string.IsNullOrEmpty(newEtag)) meta.ETag = newEtag;
                        meta.FetchedAt = now.ToString("yyyy-MM-dd'T'HH:mm:sszzz");
                        SaveCache(null, meta);

                        NameSourceFetchResult cached;
                        if (TryLoadCache(out cached))
                        {
                            cached.FromCache = false;
                            cached.NotModified = true;
                            cached.FetchedAt = now;
                            return cached;
                        }
                    }

                    if (httpRes.StatusCode == HttpStatusCode.Unauthorized || httpRes.StatusCode == HttpStatusCode.Forbidden)
                    {
                        NameSourceFetchResult cached;
                        if (TryLoadCache(out cached))
                        {
                            cached.Unauthorized = true;
                            cached.ErrorMessage = "APIキーの認証に失敗しました（HTTP " + (int)httpRes.StatusCode + "）。保存済みキャッシュを使用しています。";
                            return cached;
                        }
                        return new NameSourceFetchResult
                        {
                            Success = false,
                            Unauthorized = true,
                            ErrorMessage = "APIキーの認証に失敗しました（HTTP " + (int)httpRes.StatusCode + "）。APIキーを確認してください。"
                        };
                    }
                }

                string reason = httpRes != null
                    ? "サーバー応答エラー（HTTP " + (int)httpRes.StatusCode + "）"
                    : "サーバーに接続できませんでした（" + ex.Message + "）";

                NameSourceFetchResult fallback;
                if (TryLoadCache(out fallback))
                {
                    fallback.ErrorMessage = reason;
                    return fallback;
                }
                return new NameSourceFetchResult
                {
                    Success = false,
                    ErrorMessage = "指示書デスクに接続できないためラベル定義を読み込めません。\r\n" + reason
                };
            }
            catch (Exception ex)
            {
                NameSourceFetchResult fallback;
                if (TryLoadCache(out fallback))
                {
                    fallback.ErrorMessage = ex.Message;
                    return fallback;
                }
                return new NameSourceFetchResult
                {
                    Success = false,
                    ErrorMessage = "指示書デスクに接続できないためラベル定義を読み込めません。\r\n" + ex.Message
                };
            }
        }

        static void TryExtractTopMeta(string json, out string revision, out string generatedAt)
        {
            revision = "";
            generatedAt = "";
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                IDictionary root = ser.DeserializeObject(json) as IDictionary;
                if (root == null) return;
                revision = Str(root, "revision");
                generatedAt = Str(root, "generatedAt");
            }
            catch { }
        }

        static void AtomicWriteText(string path, string content)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static string Str(IDictionary d, string key)
        {
            if (d == null || !d.Contains(key) || d[key] == null) return "";
            return Convert.ToString(d[key]) ?? "";
        }

        static DateTimeOffset? ParseDate(string s)
        {
            DateTimeOffset dt;
            if (!string.IsNullOrEmpty(s) && DateTimeOffset.TryParse(s, out dt)) return dt;
            return null;
        }
    }
}
