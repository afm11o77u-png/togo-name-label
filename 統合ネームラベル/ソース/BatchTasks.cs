using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Xml;

namespace UnifiedLabels
{
    /// <summary>タスク／履歴の状態。Print() 成功だけでは完了にしない。</summary>
    public enum BatchTaskStatus
    {
        Pending = 0,           // 未発行
        Sending = 1,           // 送信中
        SentAwaitingConfirm = 2, // 送信済み・完了確認待ち
        CompletedConfirmed = 3,  // 作業者確認済み完了
        Failed = 4             // 失敗／要確認
    }

    public sealed class LabelDataSnapshot
    {
        public int Digits = 4;
        public int EmphasisStart = -1, EmphasisLength;
        public string ColorDepartment = "";
        public string Header = "", Role = "", Person = "", Number = "", Title = "";
        public string LowerName = "";
        public bool HasLowerName;
        public string CustomColor = "";
        public float HeaderFontPt, RoleFontPt, PersonFontPt, NumberFontPt, LowerNameFontPt;
        public bool HeaderFontSet, RoleFontSet, PersonFontSet, NumberFontSet, LowerNameFontSet;
        public bool NameOnly;

        public static LabelDataSnapshot From(LabelData d)
        {
            if(d==null) return new LabelDataSnapshot();
            return new LabelDataSnapshot {
                Digits=d.Digits, EmphasisStart=d.EmphasisStart, EmphasisLength=d.EmphasisLength,
                ColorDepartment=d.ColorDepartment??"", Header=d.Header??"", Role=d.Role??"",
                Person=d.Person??"", Number=d.Number??"", Title=d.Title??"", CustomColor=d.CustomColor??"",
                LowerName=d.LowerName??"", HasLowerName=d.HasLowerName,
                HeaderFontPt=d.HeaderFontPt, RoleFontPt=d.RoleFontPt, PersonFontPt=d.PersonFontPt, NumberFontPt=d.NumberFontPt, LowerNameFontPt=d.LowerNameFontPt,
                HeaderFontSet=d.HeaderFontSet, RoleFontSet=d.RoleFontSet, PersonFontSet=d.PersonFontSet, NumberFontSet=d.NumberFontSet, LowerNameFontSet=d.LowerNameFontSet,
                NameOnly=d.NameOnly
            };
        }
        public LabelData ToLabelData()
        {
            return new LabelData {
                Digits=Digits, EmphasisStart=EmphasisStart, EmphasisLength=EmphasisLength,
                ColorDepartment=ColorDepartment??"", Header=Header??"", Role=Role??"",
                Person=Person??"", Number=Number??"", Title=Title??"", CustomColor=CustomColor??"",
                LowerName=LowerName??"", HasLowerName=HasLowerName,
                HeaderFontPt=HeaderFontPt, RoleFontPt=RoleFontPt, PersonFontPt=PersonFontPt, NumberFontPt=NumberFontPt, LowerNameFontPt=LowerNameFontPt,
                HeaderFontSet=HeaderFontSet, RoleFontSet=RoleFontSet, PersonFontSet=PersonFontSet, NumberFontSet=NumberFontSet, LowerNameFontSet=LowerNameFontSet,
                NameOnly=NameOnly
            };
        }
        public LabelDataSnapshot Clone() { return From(ToLabelData()); }
    }

    public sealed class BatchPrintHistoryEntry
    {
        public string Id = Guid.NewGuid().ToString("N");
        public DateTime At = DateTime.Now;
        public BatchTaskStatus StatusAfter = BatchTaskStatus.SentAwaitingConfirm;
        public string Note = "";
        public string ColorGroup = "";
        public bool IsReprint;
        public LabelDataSnapshot Content = new LabelDataSnapshot();
    }

    /// <summary>登録時点の顧客・形式・印字内容・プリンタ設定を保持（後の画面変更の影響を受けない）。</summary>
    public sealed class BatchTask
    {
        public string Id = Guid.NewGuid().ToString("N");
        public DateTime CreatedAt = DateTime.Now;
        public DateTime UpdatedAt = DateTime.Now;
        public BatchTaskStatus Status = BatchTaskStatus.Pending;
        public int Kind;
        public string CustomerName = "";
        public string FormatName = "";
        public bool Small;
        public LabelDataSnapshot Data = new LabelDataSnapshot();
        public string PrinterName = "";
        public string PaperName = "";
        public int PaperWidth, PaperHeight;
        public bool Landscape;
        public decimal OffsetX, OffsetY;
        public short Copies = 1;
        public string ColorGroup = "";
        public string LastError = "";
        public readonly List<BatchPrintHistoryEntry> History = new List<BatchPrintHistoryEntry>();

        public BatchTask CloneTask(bool asNew)
        {
            BatchTask t=new BatchTask {
                Id=asNew?Guid.NewGuid().ToString("N"):Id,
                CreatedAt=asNew?DateTime.Now:CreatedAt,
                UpdatedAt=DateTime.Now,
                Status=asNew?BatchTaskStatus.Pending:Status,
                Kind=Kind, CustomerName=CustomerName, FormatName=FormatName, Small=Small,
                Data=Data.Clone(), PrinterName=PrinterName, PaperName=PaperName,
                PaperWidth=PaperWidth, PaperHeight=PaperHeight, Landscape=Landscape,
                OffsetX=OffsetX, OffsetY=OffsetY, Copies=Copies, ColorGroup=ColorGroup,
                LastError=asNew?"":LastError
            };
            if(!asNew) foreach(BatchPrintHistoryEntry h in History) {
                t.History.Add(new BatchPrintHistoryEntry {
                    Id=h.Id, At=h.At, StatusAfter=h.StatusAfter, Note=h.Note,
                    ColorGroup=h.ColorGroup, IsReprint=h.IsReprint, Content=h.Content.Clone()
                });
            }
            return t;
        }
    }

    public static class BatchValidation
    {
        /// <summary>通常印刷用 Validate に加え、色確認用 Groups がある形式は区分選択を必須にする。</summary>
        public static string ValidateForTask(int kind, LabelData d)
        {
            if(kind<0 || kind>=LabelCatalog.Items.Length) return "ラベル形式が不正です。";
            if(BigNameLabel.IsBig(LabelCatalog.Items[kind])) {
                string fontError=BigNameLabel.MissingFontMessage(LabelCatalog.Items[kind]);
                if(fontError!=null) return fontError;
                return "この形式はタスクに追加できません。1枚ずつ印刷してください。";
            }
            if(DeptNamePairLabel.IsDeptNamePair(LabelCatalog.Items[kind]))
                return "この形式はタスクに追加できません。1枚ずつ印刷してください。";
            string error=LabelRenderer.Validate(kind,d);
            if(error!=null) return error;
            LabelSpec s=LabelCatalog.Items[kind];
            // 一覧にない部署：印刷は可能だが、タスクにはラベル色の選択が必須
            if(LabelCatalog.IsUnlistedDepartment(kind,d))
                return string.IsNullOrWhiteSpace(d.CustomColor)?"一覧にない部署です。部署欄の下の「ラベル色」を選択してください。":null;
            // 手動ラベル色（部署なし）：印刷は未選択でも可。タスク追加時だけ必須
            if(s.ManualLabelColor && !LabelCatalog.IsManualLabelColor(d.CustomColor))
                return "ラベル色を選択してください。タスクに追加するには、名前の上の「ラベル色」で白・青・緑・赤・黄のいずれかを選んでください。";
            string[] groups=LabelCatalog.ColorGroups(kind);
            if(groups.Length>0 && !LabelCatalog.ColorGroupAffectsPrint(kind)) {
                if(Array.IndexOf(groups,LabelCatalog.SelectedGroup(kind,d))<0)
                    return (s.ColorCaption==""?"区分":s.ColorCaption)+"を選択してラベルの色を確認してください。";
            }
            return null;
        }

        /// <summary>区分コンボが無く、カタログ色が先方指定のとき（タスク用に手入力が必要）。</summary>
        public static bool NeedsClientColorInput(int kind, LabelData d)
        {
            if(kind<0 || kind>=LabelCatalog.Items.Length) return false;
            if(LabelCatalog.ColorGroups(kind).Length>0) return false;
            string fixedColor=LabelCatalog.Items[kind].FixedColor??"";
            if(fixedColor.IndexOf("先方から指定",StringComparison.Ordinal)>=0) return true;
            string color=LabelCatalog.ColorName(kind,d??new LabelData());
            return !string.IsNullOrEmpty(color) && color.IndexOf("先方から指定",StringComparison.Ordinal)>=0;
        }

        /// <summary>発行色名を正規化。未指定・先方指定・？付きは白と分離し「色未指定」。</summary>
        public static string NormalizeIssueColor(string color)
        {
            if(string.IsNullOrEmpty(color) || color=="未指定" || color=="先方から指定") return "色未指定";
            if(color.IndexOf('？')>=0 || color.IndexOf('?')>=0) return "色未指定";
            return color;
        }

        /// <summary>発行グループ名。未指定は白と分離し「色未指定」にする（自動で白にしない）。</summary>
        public static string IssueColorGroup(int kind, LabelData d)
        {
            return IssueColorGroup(kind,d,null);
        }

        /// <summary>先方指定形式で手入力色があるときはそれを発行グループにする。</summary>
        public static string IssueColorGroup(int kind, LabelData d, string clientColorOverride)
        {
            if(NeedsClientColorInput(kind,d) && !string.IsNullOrWhiteSpace(clientColorOverride))
                return NormalizeIssueColor(clientColorOverride.Trim().Replace('　',' '));
            return NormalizeIssueColor(LabelCatalog.ColorName(kind,d));
        }

        public static string StatusText(BatchTaskStatus s)
        {
            switch(s) {
                case BatchTaskStatus.Pending: return "未発行";
                case BatchTaskStatus.Sending: return "送信中";
                case BatchTaskStatus.SentAwaitingConfirm: return "送信済み・完了確認待ち";
                case BatchTaskStatus.CompletedConfirmed: return "作業者確認済み完了";
                case BatchTaskStatus.Failed: return "失敗／要確認";
                default: return s.ToString();
            }
        }

        /// <summary>再起動後に送信中のまま残ったタスクは要確認へ。送信済みは自動再送しない。</summary>
        public static void RecoverInterrupted(IList<BatchTask> tasks)
        {
            foreach(BatchTask t in tasks) {
                if(t.Status==BatchTaskStatus.Sending) {
                    t.Status=BatchTaskStatus.Failed;
                    t.LastError="送信中に中断されました。二重印刷を避けるため自動再送しません。状態を確認してください。";
                    t.UpdatedAt=DateTime.Now;
                }
            }
        }
    }

    public sealed class BatchTaskStore
    {
        readonly string path;
        public readonly List<BatchTask> Tasks=new List<BatchTask>();
        public BatchTaskStore(string file) {
            path=file;
            if(File.Exists(path)) Load();
            BatchValidation.RecoverInterrupted(Tasks);
        }
        public static string DefaultPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UnifiedNameLabels","batch-tasks.xml");
        }
        public void Add(BatchTask task) { Tasks.Add(task); Save(); }
        public void Remove(string id) {
            for(int i=Tasks.Count-1;i>=0;i--) if(Tasks[i].Id==id) Tasks.RemoveAt(i);
            Save();
        }
        public BatchTask Find(string id) {
            foreach(BatchTask t in Tasks) if(t.Id==id) return t;
            return null;
        }
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            XmlDocument d=new XmlDocument();
            XmlElement root=d.CreateElement("batchTasks");
            d.AppendChild(root);
            foreach(BatchTask t in Tasks) root.AppendChild(WriteTask(d,t));
            string tmp=path+".tmp";
            d.Save(tmp);
            if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
        }
        void Load()
        {
            XmlDocument d=new XmlDocument();
            d.Load(path);
            Tasks.Clear();
            foreach(XmlElement n in d.SelectNodes("/batchTasks/task")) Tasks.Add(ReadTask(n));
        }
        static XmlElement WriteTask(XmlDocument d, BatchTask t)
        {
            XmlElement n=d.CreateElement("task");
            n.SetAttribute("id",t.Id);
            n.SetAttribute("created",t.CreatedAt.ToString("o"));
            n.SetAttribute("updated",t.UpdatedAt.ToString("o"));
            n.SetAttribute("status",((int)t.Status).ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("kind",t.Kind.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("customer",t.CustomerName);
            n.SetAttribute("format",t.FormatName);
            n.SetAttribute("small",t.Small?"1":"0");
            n.SetAttribute("printer",t.PrinterName??"");
            n.SetAttribute("paper",t.PaperName??"");
            n.SetAttribute("paperW",t.PaperWidth.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("paperH",t.PaperHeight.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("landscape",t.Landscape?"1":"0");
            n.SetAttribute("ox",t.OffsetX.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("oy",t.OffsetY.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("copies",t.Copies.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("color",t.ColorGroup??"");
            n.SetAttribute("error",t.LastError??"");
            n.AppendChild(WriteData(d,t.Data));
            foreach(BatchPrintHistoryEntry h in t.History) {
                XmlElement he=d.CreateElement("history");
                he.SetAttribute("id",h.Id);
                he.SetAttribute("at",h.At.ToString("o"));
                he.SetAttribute("status",((int)h.StatusAfter).ToString(CultureInfo.InvariantCulture));
                he.SetAttribute("note",h.Note??"");
                he.SetAttribute("color",h.ColorGroup??"");
                he.SetAttribute("reprint",h.IsReprint?"1":"0");
                he.AppendChild(WriteData(d,h.Content));
                n.AppendChild(he);
            }
            return n;
        }
        static XmlElement WriteData(XmlDocument d, LabelDataSnapshot s)
        {
            XmlElement n=d.CreateElement("data");
            n.SetAttribute("digits",s.Digits.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("emphS",s.EmphasisStart.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("emphL",s.EmphasisLength.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("colorDept",s.ColorDepartment??"");
            n.SetAttribute("header",s.Header??"");
            n.SetAttribute("role",s.Role??"");
            n.SetAttribute("title",s.Title??"");
            if(!string.IsNullOrEmpty(s.CustomColor)) n.SetAttribute("customColor",s.CustomColor);
            n.SetAttribute("person",s.Person??"");
            if(s.HasLowerName) n.SetAttribute("lowerName",s.LowerName??"");
            n.SetAttribute("number",s.Number??"");
            n.SetAttribute("hPt",s.HeaderFontPt.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("rPt",s.RoleFontPt.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("pPt",s.PersonFontPt.ToString(CultureInfo.InvariantCulture));
            n.SetAttribute("nPt",s.NumberFontPt.ToString(CultureInfo.InvariantCulture));
            if(s.LowerNameFontSet) {
                n.SetAttribute("lowerPt",s.LowerNameFontPt.ToString(CultureInfo.InvariantCulture));
                n.SetAttribute("lowerSet","1");
            }
            n.SetAttribute("hSet",s.HeaderFontSet?"1":"0");
            n.SetAttribute("rSet",s.RoleFontSet?"1":"0");
            n.SetAttribute("pSet",s.PersonFontSet?"1":"0");
            n.SetAttribute("nSet",s.NumberFontSet?"1":"0");
            if(s.NameOnly) n.SetAttribute("nameOnly","1");
            return n;
        }
        static BatchTask ReadTask(XmlElement n)
        {
            BatchTask t=new BatchTask {
                Id=n.GetAttribute("id"),
                CreatedAt=ParseDate(n.GetAttribute("created")),
                UpdatedAt=ParseDate(n.GetAttribute("updated")),
                Status=(BatchTaskStatus)Int32.Parse(n.GetAttribute("status"),CultureInfo.InvariantCulture),
                Kind=Int32.Parse(n.GetAttribute("kind"),CultureInfo.InvariantCulture),
                CustomerName=n.GetAttribute("customer"),
                FormatName=n.GetAttribute("format"),
                Small=n.GetAttribute("small")=="1",
                PrinterName=n.GetAttribute("printer"),
                PaperName=n.GetAttribute("paper"),
                PaperWidth=ParseInt(n.GetAttribute("paperW")),
                PaperHeight=ParseInt(n.GetAttribute("paperH")),
                Landscape=n.GetAttribute("landscape")=="1",
                OffsetX=ParseDec(n.GetAttribute("ox")),
                OffsetY=ParseDec(n.GetAttribute("oy")),
                Copies=(short)Math.Max(1,ParseInt(n.GetAttribute("copies"))),
                ColorGroup=n.GetAttribute("color"),
                LastError=n.GetAttribute("error"),
                Data=ReadData(n.SelectSingleNode("data") as XmlElement)
            };
            foreach(XmlElement he in n.SelectNodes("history")) {
                t.History.Add(new BatchPrintHistoryEntry {
                    Id=he.GetAttribute("id"),
                    At=ParseDate(he.GetAttribute("at")),
                    StatusAfter=(BatchTaskStatus)Int32.Parse(he.GetAttribute("status"),CultureInfo.InvariantCulture),
                    Note=he.GetAttribute("note"),
                    ColorGroup=he.GetAttribute("color"),
                    IsReprint=he.GetAttribute("reprint")=="1",
                    Content=ReadData(he.SelectSingleNode("data") as XmlElement)
                });
            }
            return t;
        }
        static LabelDataSnapshot ReadData(XmlElement n)
        {
            if(n==null) return new LabelDataSnapshot();
            return new LabelDataSnapshot {
                Digits=ParseInt(n.GetAttribute("digits")),
                EmphasisStart=ParseInt(n.GetAttribute("emphS")),
                EmphasisLength=ParseInt(n.GetAttribute("emphL")),
                ColorDepartment=n.GetAttribute("colorDept"),
                Header=n.GetAttribute("header"),
                Role=n.GetAttribute("role"),
                Title=n.GetAttribute("title"),
                CustomColor=n.GetAttribute("customColor"),
                Person=n.GetAttribute("person"),
                HasLowerName=n.HasAttribute("lowerName"),
                LowerName=n.GetAttribute("lowerName"),
                Number=n.GetAttribute("number"),
                HeaderFontPt=ParseFloat(n.GetAttribute("hPt")),
                RoleFontPt=ParseFloat(n.GetAttribute("rPt")),
                PersonFontPt=ParseFloat(n.GetAttribute("pPt")),
                NumberFontPt=ParseFloat(n.GetAttribute("nPt")),
                LowerNameFontPt=ParseFloat(n.GetAttribute("lowerPt")),
                HeaderFontSet=n.GetAttribute("hSet")=="1",
                RoleFontSet=n.GetAttribute("rSet")=="1",
                NameOnly=n.GetAttribute("nameOnly")=="1",
                PersonFontSet=n.GetAttribute("pSet")=="1",
                NumberFontSet=n.GetAttribute("nSet")=="1",
                LowerNameFontSet=n.GetAttribute("lowerSet")=="1"
            };
        }
        static DateTime ParseDate(string s) {
            DateTime dt; return DateTime.TryParse(s,null,DateTimeStyles.RoundtripKind,out dt)?dt:DateTime.Now;
        }
        static int ParseInt(string s) { int v; return Int32.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out v)?v:0; }
        static decimal ParseDec(string s) { decimal v; return Decimal.TryParse(s,NumberStyles.Number,CultureInfo.InvariantCulture,out v)?v:0m; }
        static float ParseFloat(string s) { float v; return float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out v)?v:0f; }
    }

    /// <summary>実機印刷の代わりに記録できる送信口（検証用）。</summary>
    public interface IBatchJobSender
    {
        /// <summary>ジョブ送信。成功で true。例外または false は失敗。</summary>
        bool Send(BatchTask task);
    }

    public sealed class RecordingBatchJobSender : IBatchJobSender
    {
        public readonly List<BatchTask> Sent=new List<BatchTask>();
        public bool ThrowOnSend;
        public int FailAfter=-1;
        public bool Send(BatchTask task)
        {
            if(ThrowOnSend) throw new InvalidOperationException("simulated send failure");
            if(FailAfter>=0 && Sent.Count>=FailAfter) return false;
            Sent.Add(task.CloneTask(false));
            return true;
        }
    }

    public sealed class PrintDocumentBatchJobSender : IBatchJobSender
    {
        public static PaperSize ChoosePaper(System.Collections.IEnumerable available, bool small)
        {
            if(available==null) return null;
            string length=small?"24":"80";
            foreach(PaperSize paper in available) {
                if(paper==null || string.IsNullOrEmpty(paper.PaperName)) continue;
                string name=paper.PaperName.Normalize(NormalizationForm.FormKC);
                if(System.Text.RegularExpressions.Regex.IsMatch(name,@"(?<!\d)50(?!\d)")
                    && System.Text.RegularExpressions.Regex.IsMatch(name,@"(?<!\d)"+length+@"(?!\d)"))
                    return paper;
            }
            return null;
        }

        public static bool IsPaperMismatch(string paperName, bool small)
        {
            if(string.IsNullOrEmpty(paperName)) return false;
            string name=paperName.Normalize(NormalizationForm.FormKC);
            if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"(?<!\d)50(?!\d)")) return false;
            string expected=small?"24":"80";
            string opposite=small?"80":"24";
            return System.Text.RegularExpressions.Regex.IsMatch(name,@"(?<!\d)"+opposite+@"(?!\d)")
                && !System.Text.RegularExpressions.Regex.IsMatch(name,@"(?<!\d)"+expected+@"(?!\d)");
        }

        public static PaperSize ResolvePaperSize(System.Collections.IEnumerable available, BatchTask task)
        {
            if(available==null || task==null) return null;
            if(!string.IsNullOrEmpty(task.PaperName) && !IsPaperMismatch(task.PaperName,task.Small)) {
                foreach(PaperSize p in available) {
                    if(p!=null && p.PaperName==task.PaperName && (task.PaperWidth==0 || (p.Width==task.PaperWidth && p.Height==task.PaperHeight)))
                        return p;
                }
            }
            return ChoosePaper(available,task.Small);
        }

        public bool Send(BatchTask task)
        {
            using(PrintDocument doc=new PrintDocument()) {
                doc.PrinterSettings.PrinterName=task.PrinterName;
                if(!doc.PrinterSettings.IsValid) throw new InvalidOperationException("プリンターが無効です: "+task.PrinterName);
                doc.PrinterSettings.Copies=task.Copies;
                doc.DefaultPageSettings.Landscape=task.Landscape;
                PaperSize resolved=ResolvePaperSize(doc.PrinterSettings.PaperSizes,task);
                if(resolved!=null) doc.DefaultPageSettings.PaperSize=resolved;
                doc.DocumentName="一括ネームラベル - "+task.CustomerName+" - "+task.FormatName;
                LabelData data=task.Data.ToLabelData();
                int kind=task.Kind;
                PrintOffset offset=new PrintOffset(task.OffsetX,task.OffsetY);
                doc.PrintPage+=delegate(object sender,PrintPageEventArgs e) {
                    LabelRenderer.PrintLabel(e.Graphics,e.PageBounds,kind,data,offset);
                    e.HasMorePages=false;
                };
                doc.Print();
            }
            return true;
        }
    }

    /// <summary>検証用：送信成功後に保存先をディレクトリに置き換え、次の保存を失敗させる。</summary>
    sealed class SaveBreakingBatchJobSender : IBatchJobSender
    {
        readonly string path;
        public SaveBreakingBatchJobSender(string path) { this.path=path; }
        public bool Send(BatchTask task)
        {
            if(File.Exists(path)) File.Delete(path);
            Directory.CreateDirectory(path);
            return true;
        }
    }

    public delegate bool BatchConfirmHandler(string title, string message);
    public delegate void BatchStatusHandler(string message);

    /// <summary>色別グループ化・確認一時停止付きの一括発行。</summary>
    public sealed class BatchIssueRunner
    {
        public BatchConfirmHandler Confirm=delegate(string t,string m) {
            return MessageBox.Show(m,t,MessageBoxButtons.OKCancel,MessageBoxIcon.Information)==DialogResult.OK;
        };
        /// <summary>はい／いいえ確認。true＝はい。</summary>
        public BatchConfirmHandler ConfirmYesNo=delegate(string t,string m) {
            return MessageBox.Show(m,t,MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes;
        };
        public BatchStatusHandler Report=delegate(string m) { };
        public IBatchJobSender Sender=new PrintDocumentBatchJobSender();

        public int JobsSent { get; private set; }
        public bool Cancelled { get; private set; }
        /// <summary>送信成功後の保存失敗。タスクは送信済みのまま（再発行対象にしない）。</summary>
        public readonly List<string> SaveErrors=new List<string>();
        public string StopReason { get; private set; }

        public List<List<BatchTask>> GroupByColor(IEnumerable<BatchTask> tasks)
        {
            Dictionary<string,List<BatchTask>> map=new Dictionary<string,List<BatchTask>>();
            List<string> order=new List<string>();
            foreach(BatchTask t in tasks) {
                string key=string.IsNullOrEmpty(t.ColorGroup)?BatchValidation.IssueColorGroup(t.Kind,t.Data.ToLabelData()):t.ColorGroup;
                t.ColorGroup=key;
                List<BatchTask> list;
                if(!map.TryGetValue(key,out list)) { list=new List<BatchTask>(); map[key]=list; order.Add(key); }
                list.Add(t);
            }
            List<List<BatchTask>> groups=new List<List<BatchTask>>();
            foreach(string k in order) groups.Add(map[k]);
            return groups;
        }

        /// <summary>発行対象を再検証し、不正は除外して errors に行情報を返す。</summary>
        public List<BatchTask> FilterReady(IEnumerable<BatchTask> source, List<string> errors)
        {
            List<BatchTask> ready=new List<BatchTask>();
            int row=0;
            foreach(BatchTask t in source) {
                row++;
                if(t.Status==BatchTaskStatus.SentAwaitingConfirm || t.Status==BatchTaskStatus.CompletedConfirmed || t.Status==BatchTaskStatus.Sending) {
                    errors.Add("行"+row+"（"+t.CustomerName+"／"+t.FormatName+"）: 送信済みまたは送信中のため対象外（二重印刷防止）");
                    continue;
                }
                string err=BatchValidation.ValidateForTask(t.Kind,t.Data.ToLabelData());
                if(err!=null) { errors.Add("行"+row+"（"+t.CustomerName+"／"+t.Data.Person+"）: "+err); continue; }
                ready.Add(t);
            }
            return ready;
        }

        public void Run(IList<BatchTask> tasks, BatchTaskStore store, bool reprint)
        {
            JobsSent=0; Cancelled=false; StopReason=""; SaveErrors.Clear();
            List<string> errors=new List<string>();
            List<BatchTask> ready=FilterReady(tasks,errors);
            if(errors.Count>0 && ready.Count==0) {
                StopReason=string.Join("\r\n",errors.ToArray());
                return;
            }
            if(errors.Count>0) {
                if(!Confirm("入力エラー",string.Join("\r\n",errors.ToArray())+"\r\n\r\nエラー行を除いて続行しますか？")) {
                    Cancelled=true; StopReason="入力エラーで中止"; return;
                }
            }
            List<List<BatchTask>> groups=GroupByColor(ready);
            for(int gi=0;gi<groups.Count;gi++) {
                List<BatchTask> group=groups[gi];
                string color=group[0].ColorGroup;
                string paperMsg=color=="色未指定"
                    ?"【色未指定】グループです。白ラベルと混ぜず、作業者が用紙色を明示確認してください。\r\n前色の出力が終わっていることを確認し、用紙をセットしてから OK を押してください。"
                    :"ラベル色【"+color+"】の用紙をセットしてください。\r\n前色の出力が終わっていることを確認してから OK を押してください（最初の色も確認が必要です）。";
                if(!Confirm("用紙・色の確認（"+(gi+1)+"/"+groups.Count+"）",paperMsg+"\r\n対象 "+group.Count+" 件")) {
                    Cancelled=true; StopReason="色確認でキャンセル（以降のジョブは送信しません）"; return;
                }
                foreach(BatchTask t in group) {
                    string recheck=BatchValidation.ValidateForTask(t.Kind,t.Data.ToLabelData());
                    if(recheck!=null) {
                        t.Status=BatchTaskStatus.Failed; t.LastError=recheck; t.UpdatedAt=DateTime.Now;
                        if(store!=null) store.Save();
                        if(!Confirm("再検証エラー","タスク（"+t.Data.Person+"）: "+recheck+"\r\nこのタスクを飛ばして続行しますか？")) {
                            Cancelled=true; StopReason="再検証エラーで中断"; return;
                        }
                        continue;
                    }
                    t.Status=BatchTaskStatus.Sending; t.UpdatedAt=DateTime.Now; t.LastError="";
                    if(store!=null) store.Save();
                    Report("送信中: "+t.CustomerName+" / "+t.Data.Person+" ["+color+"]");
                    try {
                        if(!Sender.Send(t)) throw new InvalidOperationException("ジョブ送信が拒否されました");
                        t.Status=BatchTaskStatus.SentAwaitingConfirm;
                        t.History.Add(new BatchPrintHistoryEntry {
                            At=DateTime.Now, StatusAfter=BatchTaskStatus.SentAwaitingConfirm,
                            Note=reprint?"再印刷で送信":"一括発行で送信", ColorGroup=color, IsReprint=reprint,
                            Content=t.Data.Clone()
                        });
                        t.UpdatedAt=DateTime.Now;
                        JobsSent++;
                    } catch(Exception ex) {
                        t.Status=BatchTaskStatus.Failed;
                        t.LastError=ex.Message;
                        t.History.Add(new BatchPrintHistoryEntry {
                            At=DateTime.Now, StatusAfter=BatchTaskStatus.Failed,
                            Note=ex.Message, ColorGroup=color, IsReprint=reprint, Content=t.Data.Clone()
                        });
                        t.UpdatedAt=DateTime.Now;
                        if(store!=null) store.Save();
                        if(!ConfirmYesNo("送信失敗",ex.Message+"\r\n以降のジョブ送信を中止しますか？（はい＝中止／いいえ＝続行）")) {
                            // No = continue
                        } else {
                            Cancelled=true; StopReason="送信失敗後に中断"; return;
                        }
                        continue;
                    }
                    // 送信成功後の保存失敗は送信失敗と区別する（Failed にすると再発行で二重印刷になる）
                    try {
                        if(store!=null) store.Save();
                    } catch(Exception ex) {
                        string msg="送信済みですが保存に失敗しました（再発行しないでください）: "+t.CustomerName+" / "+t.Data.Person+": "+ex.Message;
                        SaveErrors.Add(msg);
                        Report(msg);
                    }
                }
                if(!Confirm("完了確認","色【"+color+"】のジョブ送信が終わりました。\r\nプリンター出力が終わっていることを確認したら OK。\r\nまだの場合はキャンセルで中断（次色は送りません）。")) {
                    Cancelled=true; StopReason="完了確認で中断（次色未送信）"; return;
                }
                foreach(BatchTask t in group) {
                    if(t.Status==BatchTaskStatus.SentAwaitingConfirm) {
                        t.Status=BatchTaskStatus.CompletedConfirmed;
                        t.UpdatedAt=DateTime.Now;
                        t.History.Add(new BatchPrintHistoryEntry {
                            At=DateTime.Now, StatusAfter=BatchTaskStatus.CompletedConfirmed,
                            Note="作業者確認済み", ColorGroup=color, IsReprint=reprint, Content=t.Data.Clone()
                        });
                    }
                }
                if(store!=null) store.Save();
            }
        }
    }

    public sealed class BatchImportResult
    {
        public readonly List<BatchTask> Tasks=new List<BatchTask>();
        public readonly List<string> Errors=new List<string>();
        public bool HasErrors { get { return Errors.Count>0; } }
    }

    public static class BatchImport
    {
        public static readonly string[] TemplateHeaders=new string[] {
            "顧客","形式","大/小","部署","区分","役職","ふりがな","氏名","番号","部数"
        };

        public static string TemplateCsv()
        {
            StringBuilder sb=new StringBuilder();
            sb.AppendLine(string.Join(",",TemplateHeaders));
            // 列: 顧客,形式,大/小,部署,区分,役職,ふりがな,氏名,番号,部数
            sb.AppendLine("サンプル商事,小ネーム（フルネーム）,小,,日中,,,山田 太郎,,1");
            sb.AppendLine("サンプル商事,小ネーム（フルネーム）,小,,夜間,,,佐藤 花子,,1");
            return sb.ToString();
        }

        public static void WriteTemplate(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            // Excel で開ける UTF-8 BOM CSV
            File.WriteAllText(path,TemplateCsv(),new UTF8Encoding(true));
        }

        public static BatchImportResult FromClipboardText(string text, Func<BatchTask,BatchTask> enrich)
        {
            return FromRows(ParseDelimited(text),enrich);
        }

        public static BatchImportResult FromCsvFile(string path, Func<BatchTask,BatchTask> enrich)
        {
            string text=File.ReadAllText(path,DetectEncoding(path));
            return FromRows(ParseDelimited(text),enrich);
        }

        static Encoding DetectEncoding(string path)
        {
            byte[] bom=new byte[3];
            using(FileStream fs=File.OpenRead(path)) { int n=fs.Read(bom,0,3); if(n>=3 && bom[0]==0xEF && bom[1]==0xBB && bom[2]==0xBF) return new UTF8Encoding(true); }
            return Encoding.GetEncoding(932);
        }

        public static List<string[]> ParseDelimited(string text)
        {
            List<string[]> rows=new List<string[]>();
            if(string.IsNullOrEmpty(text)) return rows;
            string[] lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            char sep='\0';
            foreach(string line in lines) {
                if(line.Trim().Length==0) continue;
                if(sep=='\0') sep=line.IndexOf('\t')>=0?'\t':',';
                rows.Add(SplitLine(line,sep));
            }
            return rows;
        }

        static string[] SplitLine(string line, char sep)
        {
            List<string> cells=new List<string>();
            StringBuilder cur=new StringBuilder();
            bool q=false;
            for(int i=0;i<line.Length;i++) {
                char c=line[i];
                if(q) {
                    if(c=='"') {
                        if(i+1<line.Length && line[i+1]=='"') { cur.Append('"'); i++; }
                        else q=false;
                    } else cur.Append(c);
                } else {
                    if(c=='"') q=true;
                    else if(c==sep) { cells.Add(cur.ToString()); cur.Length=0; }
                    else cur.Append(c);
                }
            }
            cells.Add(cur.ToString());
            return cells.ToArray();
        }

        public static BatchImportResult FromRows(List<string[]> rows, Func<BatchTask,BatchTask> enrich)
        {
            BatchImportResult result=new BatchImportResult();
            if(rows.Count==0) { result.Errors.Add("データがありません。"); return result; }
            int start=0;
            Dictionary<string,int> map=new Dictionary<string,int>();
            if(LooksLikeHeader(rows[0])) {
                for(int i=0;i<rows[0].Length;i++) map[NormalizeHeader(rows[0][i])]=i;
                start=1;
            } else {
                for(int i=0;i<TemplateHeaders.Length;i++) map[NormalizeHeader(TemplateHeaders[i])]=i;
            }
            for(int r=start;r<rows.Count;r++) {
                string[] row=rows[r];
                int displayRow=r+1;
                try {
                    string customer=Cell(row,map,"顧客");
                    string format=Cell(row,map,"形式");
                    string size=Cell(row,map,"大/小");
                    string dept=Cell(row,map,"部署");
                    string group=Cell(row,map,"区分");
                    string role=Cell(row,map,"役職");
                    string furigana=Cell(row,map,"ふりがな");
                    string person=Cell(row,map,"氏名");
                    string number=Cell(row,map,"番号");
                    string copiesText=Cell(row,map,"部数");
                    if(string.IsNullOrWhiteSpace(customer) && string.IsNullOrWhiteSpace(person) && string.IsNullOrWhiteSpace(number))
                        continue;
                    int kind=ResolveKind(customer,format,size);
                    if(kind<0) { result.Errors.Add("行"+displayRow+": 顧客・形式を特定できません（顧客="+customer+", 形式="+format+"）"); continue; }
                    LabelSpec importSpec=LabelCatalog.Items[kind];
                    // 部署で色が決まる形式は「部署」列でも受け付ける。従来の「区分」列もそのまま使える。
                    if(string.IsNullOrWhiteSpace(group) && importSpec.ColorCaption=="部署" && !importSpec.ColorFromDepartment && LabelCatalog.DepartmentNames(kind)==null) { group=dept; dept=""; }
                    // Titles あり形式：役職＝肩書(Title)、ふりがな＝Role。旧CSV（ふりがな列なし）は役職をRoleのまま。
                    string title="", roleValue=role;
                    if(importSpec.Titles!=null) {
                        title=role;
                        roleValue=furigana!=""?furigana:"";
                    } else if(furigana!="") roleValue=furigana;
                    bool fixedHeading=kind<2 || importSpec.Layout=="HeadingName" || importSpec.Layout=="CompanyCodeName" || importSpec.Layout=="Fixed" || importSpec.Layout=="FixedSingle";
                    LabelData d=new LabelData {
                        Header=fixedHeading?(importSpec.Heading??""):dept, Role=roleValue, Title=title, Person=person, Number=number,
                        ColorDepartment=group, Digits=4
                    };
                    // 手動ラベル色の形式は「区分」列の白・青・緑・赤・黄をラベル色として使う（部署は不要）
                    if(importSpec.ManualLabelColor && LabelCatalog.IsManualLabelColor(group)) d.CustomColor=group;
                    if(kind<2 && !string.IsNullOrEmpty(number) && number.Length>=6) d.Digits=5;
                    string err=BatchValidation.ValidateForTask(kind,d);
                    if(err!=null) { result.Errors.Add("行"+displayRow+"・項目検証: "+err); continue; }
                    short copies=1;
                    if(!string.IsNullOrWhiteSpace(copiesText)) {
                        int c; if(!Int32.TryParse(copiesText.Trim(),out c) || c<1 || c>30) {
                            result.Errors.Add("行"+displayRow+"・部数: 1～30の半角数字で入力してください。"); continue;
                        }
                        copies=(short)c;
                    }
                    LabelSpec spec=LabelCatalog.Items[kind];
                    BatchTask task=new BatchTask {
                        Kind=kind,
                        CustomerName=LabelCatalog.Customers[spec.Customer],
                        FormatName=spec.Format,
                        Small=spec.Small,
                        Data=LabelDataSnapshot.From(d),
                        Copies=copies,
                        ColorGroup=BatchValidation.IssueColorGroup(kind,d),
                        Status=BatchTaskStatus.Pending
                    };
                    if(enrich!=null) task=enrich(task);
                    result.Tasks.Add(task);
                } catch(Exception ex) {
                    result.Errors.Add("行"+displayRow+": "+ex.Message);
                }
            }
            if(result.HasErrors) result.Tasks.Clear(); // 不正行を黙って登録しない
            return result;
        }

        static bool LooksLikeHeader(string[] row)
        {
            foreach(string c in row) if(NormalizeHeader(c)=="顧客" || NormalizeHeader(c)=="氏名") return true;
            return false;
        }
        static string NormalizeHeader(string s) { return (s??"").Trim().Replace("　",""); }
        static string Cell(string[] row, Dictionary<string,int> map, string key)
        {
            int i; if(!map.TryGetValue(key,out i) || i<0 || i>=row.Length) return "";
            return (row[i]??"").Trim();
        }
        static int ResolveKind(string customer, string format, string size)
        {
            int customerIndex=-1;
            for(int i=0;i<LabelCatalog.Customers.Length;i++) {
                if(UserSettings.Matches(LabelCatalog.Customers[i],customer) || LabelCatalog.Customers[i]==customer) { customerIndex=i; break; }
            }
            if(customerIndex<0) {
                for(int i=0;i<LabelCatalog.Customers.Length;i++)
                    if(LabelCatalog.Customers[i].IndexOf(customer,StringComparison.Ordinal)>=0) { customerIndex=i; break; }
            }
            if(customerIndex<0) return -1;
            if(LabelCatalog.IsHiddenCustomer(customerIndex)) return -1;
            int[] ids=LabelCatalog.ForCustomer(customerIndex);
            bool wantSmall=size.IndexOf("小",StringComparison.Ordinal)>=0;
            bool wantLarge=size.IndexOf("大",StringComparison.Ordinal)>=0;
            int best=-1;
            foreach(int id in ids) {
                LabelSpec s=LabelCatalog.Items[id];
                bool formatOk=string.IsNullOrWhiteSpace(format)
                    || s.Format==format
                    || s.Format.IndexOf(format,StringComparison.Ordinal)>=0
                    || LabelCatalog.ShortFormName(s.Format).IndexOf(format,StringComparison.Ordinal)>=0;
                if(!formatOk) continue;
                if(wantSmall && !s.Small) continue;
                if(wantLarge && s.Small) continue;
                best=id; break;
            }
            if(best>=0) return best;
            if(!string.IsNullOrWhiteSpace(format)) return -1;
            return ids.Length>0?ids[0]:-1;
        }
    }
}
