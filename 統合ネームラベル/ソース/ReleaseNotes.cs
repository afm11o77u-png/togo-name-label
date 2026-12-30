using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace UnifiedLabels
{
    /// <summary>
    /// 指示書デスクの更新内容を取得し、アプリ内の小さな画面で表示する。
    /// 証明書エラー・通信失敗・不正な JSON のときはブラウザで HTML を開く。
    /// 証明書チェックは無効化しない。
    /// </summary>
    static class ReleaseNotes
    {
        public const string BaseUrl = "https://192.168.30.140:8765";
        public const string ApiUrl = BaseUrl + "/api/name-label/release-notes";
        public const string HtmlUrl = BaseUrl + "/name-label/release-notes";
        const string UserAgent = "togo-name-label";
        const string DialogTitle = "更新内容";
        /// <summary>この版の使う人向け説明。更新内容の画面で、取得した本文の前に出す。</summary>
        public const string LocalLatestNote = "部署・氏名2段に「太字」のチェックを追加しました。最初は太字です。";
        const int TimeoutMs = 5000;
        static bool busy;

        public static void Show(Form owner)
        {
            if (busy || owner == null || owner.IsDisposed) return;
            busy = true;
            Cursor previous = owner.Cursor;
            owner.Cursor = Cursors.WaitCursor;
            ThreadPool.QueueUserWorkItem(delegate
            {
                ReleaseNotesData data = null;
                try { data = Fetch(); }
                catch { /* 証明書・タイムアウト・オフライン・不正JSON などはブラウザへ */ }
                try
                {
                    owner.BeginInvoke(new Action(delegate
                    {
                        owner.Cursor = previous;
                        busy = false;
                        if (data != null)
                        {
                            using (ReleaseNotesForm dlg = new ReleaseNotesForm(data)) dlg.ShowDialog(owner);
                            return;
                        }
                        FallbackToBrowser(owner);
                    }));
                }
                catch { busy = false; }
            });
        }

        static void PrepareNetwork()
        {
            // .NET Framework 4.8 でも既定で TLS 1.2 が有効とは限らないため明示する
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        }

        static ReleaseNotesData Fetch()
        {
            PrepareNetwork();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiUrl);
            req.UserAgent = UserAgent;
            req.Accept = "application/json";
            req.Timeout = TimeoutMs;
            req.ReadWriteTimeout = TimeoutMs;
            req.AllowAutoRedirect = true;
            string json;
            using (WebResponse res = req.GetResponse())
            using (Stream stream = res.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                json = reader.ReadToEnd();
            if (string.IsNullOrEmpty(json)) throw new Exception("empty");
            IDictionary root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary;
            if (root == null) throw new Exception("bad json");
            return ReleaseNotesData.Parse(root);
        }

        public static void FallbackToBrowser(IWin32Window owner)
        {
            MessageBox.Show(owner,
                "アプリの中に表示できませんでした。ブラウザで更新内容を開きます。",
                DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (!OpenBrowser())
            {
                MessageBox.Show(owner,
                    "ブラウザでも開けませんでした。社内ネットワークにつながっているか確認してください。\r\n\r\n" + HtmlUrl,
                    DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public static bool OpenBrowser()
        {
            try
            {
                Process.Start(new ProcessStartInfo(HtmlUrl) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }
    }

    sealed class ReleaseNotesEntry
    {
        public string FileName = "";
        public string UploadedAt = "";
        public string Notes = "";

        public static ReleaseNotesEntry Parse(object value)
        {
            IDictionary d = value as IDictionary;
            if (d == null) return null;
            ReleaseNotesEntry e = new ReleaseNotesEntry();
            if (d.Contains("file_name")) e.FileName = Convert.ToString(d["file_name"]) ?? "";
            if (d.Contains("uploaded_at")) e.UploadedAt = Convert.ToString(d["uploaded_at"]) ?? "";
            if (d.Contains("notes")) e.Notes = Convert.ToString(d["notes"]) ?? "";
            return e;
        }

        public string FormatDate()
        {
            if (string.IsNullOrEmpty(UploadedAt)) return "";
            DateTimeOffset dto;
            if (!DateTimeOffset.TryParse(UploadedAt, out dto)) return UploadedAt;
            return dto.ToOffset(TimeSpan.FromHours(9)).ToString("yyyy/MM/dd HH:mm");
        }
    }

    sealed class ReleaseNotesData
    {
        public ReleaseNotesEntry Latest;
        public readonly List<ReleaseNotesEntry> History = new List<ReleaseNotesEntry>();

        public static ReleaseNotesData Parse(IDictionary root)
        {
            ReleaseNotesData data = new ReleaseNotesData();
            if (root.Contains("latest")) data.Latest = ReleaseNotesEntry.Parse(root["latest"]);
            IEnumerable history = root.Contains("history") ? root["history"] as IEnumerable : null;
            if (history != null)
            {
                foreach (object item in history)
                {
                    ReleaseNotesEntry e = ReleaseNotesEntry.Parse(item);
                    if (e != null) data.History.Add(e);
                }
            }
            return data;
        }
    }

    sealed class ReleaseNotesForm : Form
    {
        public ReleaseNotesForm(ReleaseNotesData data)
        {
            Text = "更新内容";
            Font = new Font("Yu Gothic UI", 9);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            ClientSize = new Size(520, 500);
            MinimumSize = new Size(420, 380);
            Padding = new Padding(0);

            Panel buttons = new Panel();
            buttons.Dock = DockStyle.Bottom;
            buttons.Height = 52;
            Button openBrowser = new Button();
            openBrowser.Text = "ブラウザで開く";
            openBrowser.Width = 140;
            openBrowser.Height = 32;
            openBrowser.Left = 12;
            openBrowser.Top = 10;
            openBrowser.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            openBrowser.Click += delegate
            {
                if (!ReleaseNotes.OpenBrowser())
                {
                    MessageBox.Show(this,
                        "ブラウザで開けませんでした。社内ネットワークにつながっているか確認してください。\r\n\r\n" + ReleaseNotes.HtmlUrl,
                        "更新内容", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            Button close = new Button();
            close.Text = "閉じる";
            close.Width = 100;
            close.Height = 32;
            close.Top = 10;
            close.Left = buttons.ClientSize.Width - close.Width - 12;
            close.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            close.Click += delegate { Close(); };
            buttons.Controls.Add(openBrowser);
            buttons.Controls.Add(close);
            CancelButton = close;

            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.ColumnCount = 1;
            table.RowCount = 6;
            table.Padding = new Padding(12, 10, 12, 4);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));

            Label latestTitle = Heading("最新の更新");
            Label dateLabel = new Label();
            dateLabel.AutoSize = true;
            dateLabel.Margin = new Padding(0, 2, 0, 2);
            string dateText = (data.Latest != null) ? data.Latest.FormatDate() : "";
            dateLabel.Text = "日時：" + (dateText == "" ? "（不明）" : dateText + "（日本時間）");
            Label fileLabel = new Label();
            fileLabel.AutoSize = true;
            fileLabel.Margin = new Padding(0, 0, 0, 6);
            string fileName = (data.Latest != null) ? data.Latest.FileName : "";
            fileLabel.Text = "ファイル：" + (fileName == "" ? "（なし）" : fileName);

            string latestText = ReleaseNotes.LocalLatestNote;
            if (data.Latest != null && !string.IsNullOrEmpty(data.Latest.Notes))
                latestText = ReleaseNotes.LocalLatestNote + "\r\n" + data.Latest.Notes;
            TextBox latestNotes = NotesBox(latestText);
            Label historyTitle = Heading("更新履歴");
            historyTitle.Margin = new Padding(0, 8, 0, 4);
            TextBox historyBox = NotesBox(FormatHistory(data.History));

            table.Controls.Add(latestTitle, 0, 0);
            table.Controls.Add(dateLabel, 0, 1);
            table.Controls.Add(fileLabel, 0, 2);
            table.Controls.Add(latestNotes, 0, 3);
            table.Controls.Add(historyTitle, 0, 4);
            table.Controls.Add(historyBox, 0, 5);

            Controls.Add(table);
            Controls.Add(buttons);
        }

        static Label Heading(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font("Yu Gothic UI", 10, FontStyle.Bold);
            l.Margin = new Padding(0, 0, 0, 4);
            return l;
        }

        static TextBox NotesBox(string text)
        {
            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Vertical;
            box.WordWrap = true;
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, 0, 4);
            box.Text = text ?? "";
            box.TabStop = true;
            return box;
        }

        static string FormatHistory(List<ReleaseNotesEntry> history)
        {
            if (history == null || history.Count == 0) return "履歴はまだありません。";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < history.Count; i++)
            {
                ReleaseNotesEntry e = history[i];
                if (i > 0) sb.AppendLine().AppendLine("────────");
                string date = e.FormatDate();
                sb.Append(date == "" ? "（日時不明）" : date + "（日本時間）");
                if (!string.IsNullOrEmpty(e.FileName)) sb.Append("  ").Append(e.FileName);
                sb.AppendLine();
                if (!string.IsNullOrEmpty(e.Notes)) sb.Append(e.Notes);
                else sb.Append("（本文はありません）");
                if (!e.Notes.EndsWith("\n") && !e.Notes.EndsWith("\r")) sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
