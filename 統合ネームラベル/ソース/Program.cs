using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Windows.Forms;
using System.IO;
using System.Text;

namespace UnifiedLabels
{
    public sealed class LabelData
    {
        public int Digits = 4;
        public int EmphasisStart = -1, EmphasisLength;
        public string ColorDepartment = "";
        public string Header = "", Role = "", Person = "", Number = "";
        /// <summary>別欄形式の下段。HasLowerName が false の旧データは Person を最初のスペースで分ける。</summary>
        public string LowerName = "";
        /// <summary>LowerName を保存した新しいデータ（空の下段も含む）。</summary>
        public bool HasLowerName;
        /// <summary>部署横に併記する任意役職（ふりがな用 Role とは別）。</summary>
        public string Title = "";
        /// <summary>一覧にない部署、または手動ラベル色の形式で選んだラベル色（タスク用）。未選択は空。</summary>
        public string CustomColor = "";
        // 欄ごとのフォントサイズ(pt)。*FontSet=false または無効値ならカタログ／自動調整の既定を使う。
        public float HeaderFontPt, RoleFontPt, PersonFontPt, NumberFontPt, LowerNameFontPt;
        public bool HeaderFontSet, RoleFontSet, PersonFontSet, NumberFontSet, LowerNameFontSet;
        /// <summary>「名前のみ」印字（NameOnlyOption の形式だけ有効）。</summary>
        public bool NameOnly;
    }

    public static class LabelRenderer
    {
        public static readonly string[] Titles = { "旧形式0（小ネーム）", "旧形式1（大ネーム）", "旧形式2（Code39）", "旧形式3（QR）" };
        public static readonly int[] NumberLimits = { 5, 5, 8, 6 };
        public static Size Canvas(int kind) { return kind == 0 ? new Size(222, 120) : new Size(370, 200); }
        static void Text(Graphics g, string value, string family, float points, float x, float y)
        {
            // Coordinates are hundredths of an inch, matching the original PrintDocument.
            using (Font font = new Font(family, points * 100f / 72f, FontStyle.Bold, GraphicsUnit.Pixel))
                g.DrawString(value, font, Brushes.Black, x, y);
        }
        public static string Validate(int kind, LabelData d)
        {
            if(kind>=4) return LabelCatalog.Validate(kind,d);
            if (kind==3 && String.IsNullOrWhiteSpace(d.Header)) return "部署を選択してください。";
            if (String.IsNullOrWhiteSpace(d.Person)) return "名前を入力してください。";
            if (String.IsNullOrWhiteSpace(d.Number)) return "社員番号を入力してください。";
            if (d.Number.Length > (kind<2?d.Digits+1:NumberLimits[kind])) return "社員番号が長すぎます。選択した桁数に合わせて修正してください。";
            if (kind == 2)
            {
                if (String.IsNullOrWhiteSpace(d.Header)) return "従業員Noを入力してください。";
                if (!BarcodeRenderer.IsCode39ContentAllowed(d.Number))
                    return "社員番号には半角数字・英大文字・記号（- . 空白 $ / + %）を使用してください。";
            }
            return null;
        }
        /// <summary>印刷用の共通変換（1/100インチ単位・回転・オフセット）を適用して描画する。通常発行と一括発行の共通経路。</summary>
        public static void PrintLabel(Graphics g, Rectangle pageBounds, int kind, LabelData d, PrintOffset offset)
        {
            GraphicsState state=g.Save();
            try {
                g.PageUnit=GraphicsUnit.Inch;
                g.ScaleTransform(0.01f,0.01f);
                bool bigName=kind>=0 && kind<LabelCatalog.Items.Length && BigNameLabel.IsBig(LabelCatalog.Items[kind]);
                bool rotate=bigName || ((kind >= 0 && kind < LabelCatalog.Items.Length && LabelCatalog.Items[kind].RotatePrintOverride.HasValue)
                    ? LabelCatalog.Items[kind].RotatePrintOverride.Value
                    : (kind == 1 || (kind >= 4 && !LabelCatalog.Items[kind].Small && LabelCatalog.Items[kind].Layout != "QR")));
                if(bigName) RotateBigName(g, BigNameLabel.RotateDegrees);
                else if(rotate) { g.RotateTransform(-90); g.TranslateTransform(-pageBounds.Height,0); }
                g.TranslateTransform((float)offset.X/.254f,(float)offset.Y/.254f);
                Draw(g,kind,d);
            } finally { g.Restore(state); }
        }
        /// <summary>BigName の回転。用紙は 100×200mm 縦と決め、pageBounds の大きさは使わない。</summary>
        static void RotateBigName(Graphics g, float degrees)
        {
            const float paperHeight=787.4f, paperWidth=393.7f;
            if(degrees==-90f) { g.RotateTransform(-90); g.TranslateTransform(-paperHeight,0); return; }
            g.RotateTransform(degrees);
            if(degrees==90f) g.TranslateTransform(0,-paperWidth);
            else g.TranslateTransform(-paperHeight,0);
        }
        public static void Draw(Graphics g, int kind, LabelData d)
        {
            if(kind>=4) { LabelCatalog.Draw(g,kind,d); return; }
            string rounded = "HG丸ｺﾞｼｯｸM-PRO", gothic = "MS PGothic";
            string person = d.Person.Replace("　", " ");
            int n = d.Person.Length;
            float x = 0, y, size;
            if (kind < 2)
            {
                bool small = kind == 0;
                size = n <= 5 ? (small ? 24 : 38) : n == 6 ? (small ? 20 : 32) : n == 7 ? (small ? 16 : 26) : (small ? 13 : 25);
                size = LabelCatalog.PickFont(size, d.PersonFontSet, d.PersonFontPt);
                y = n <= 5 ? (small ? 53 : 113) : n <= 7 ? (small ? 58 : 118) : (small ? 65 : 125);
                // Large 2-row (kind 1): shift company/header down ~2.5mm (10 units of 0.01"); keep small and name Y unchanged.
                string headingText = (kind < LabelCatalog.Items.Length && !string.IsNullOrEmpty(LabelCatalog.Items[kind].Heading))
                    ? LabelCatalog.Items[kind].Heading
                    : d.Header;
                Text(g, headingText, rounded, LabelCatalog.PickFont(small ? 16 : 26, d.HeaderFontSet, d.HeaderFontPt), 0, small ? 19 : 43);
            }
            else
            {
                int[] sizes = {44,44,44,42,40,36,32,28,32,30,28,26,24,22,20,19,18,17,16};
                int[] xs = kind == 2 ? new int[] {80,80,60,50,40,15,15,10} : new int[] {104,130,110,100,90,65,65,60};
                int[] ys = kind == 2 ? new int[] {35,35,37,38,39,43,48,53} : new int[] {105,105,107,108,109,113,118,123};
                size = LabelCatalog.PickFont(sizes[Math.Min(n,18)], d.PersonFontSet, d.PersonFontPt); x = xs[Math.Min(n,7)]; y = ys[Math.Min(n,7)];
                if (kind == 2)
                {
                    Text(g, d.Header, gothic, LabelCatalog.PickFont(14, d.HeaderFontSet, d.HeaderFontPt), 74, 10);
                    Text(g, "従業員No.", gothic, 10, 0, 16);
                }
                else
                {
                    Text(g, d.Header, rounded, LabelCatalog.PickFont(26, d.HeaderFontSet, d.HeaderFontPt), 0, 25);
                    Text(g, d.Role, rounded, LabelCatalog.PickFont(22, d.RoleFontSet, d.RoleFontPt), 63, 71);
                }
            }
            // Keep original sizes where they fit; shrink long names to prevent overlap/clipping.
            // ユーザーが氏名ptを明示したときはその値を上限に縮小（未指定時は従来どおり）。
            float right = kind == 0 ? 150 : kind == 1 ? 249 : 310;
            string nameFont = LabelCatalog.Items[kind].Family;
            while (size > 5)
            {
                using (Font f = new Font(nameFont, size * 100f / 72f, FontStyle.Bold, GraphicsUnit.Pixel))
                    if (g.MeasureString(person, f).Width <= right - x) break;
                size -= 0.5f;
            }
            Text(g, person, nameFont, size, x, y);
            if (kind == 0) Text(g, d.Number, "Bahnschrift", LabelCatalog.PickFont(d.Digits==5?7:8, d.NumberFontSet, d.NumberFontPt), 154, 80);
            if (kind == 1) Text(g, d.Number, gothic, LabelCatalog.PickFont(d.Digits==5?9:10, d.NumberFontSet, d.NumberFontPt), 254, 160);
            if (kind == 2) Text(g, d.Number, gothic, LabelCatalog.PickFont(10, d.NumberFontSet, d.NumberFontPt), 110, 160);
            // 旧形式 kind=3／Layout=QR（Draw(g,3)）:
            // 社員番号は従来どおり X=15・Y=160（動かさない）。QR 60×60 の横中央を数字の横中央
            // （6桁なら 3桁目と4桁目の間）に合わせるため、QR だけ左へずらす。部署・役職・氏名は未変更。
            float qrLeft = 15f;
            if (kind == 3)
            {
                const float numberX = 15f;
                const float qrSize = 60f;
                float numberPt = LabelCatalog.PickFont(11, d.NumberFontSet, d.NumberFontPt);
                using (Font font = new Font(gothic, numberPt * 100f / 72f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.DrawString(d.Number, font, Brushes.Black, numberX, 160, StringFormat.GenericTypographic);
                    if (!String.IsNullOrWhiteSpace(d.Number))
                    {
                        float numberW = g.MeasureString(d.Number, font, int.MaxValue, StringFormat.GenericTypographic).Width;
                        qrLeft = numberX + numberW / 2f - qrSize / 2f;
                    }
                }
            }
            if (String.IsNullOrWhiteSpace(d.Number)) return;
            // QR / Code39 は BarcodeRenderer（ZXing.Net）へ集約。kind=3 は上で算出した qrLeft を使う。
            BarcodeRenderer.DrawForLabel(g, kind, d.Number, qrLeft);
        }
    }

    public sealed partial class MainForm : Form
    {
        readonly ComboBox kinds = new ComboBox(), printers = new ComboBox(), papers = new ComboBox();
        readonly ComboBox department = new ComboBox();
        readonly ComboBox colorDepartment = new ComboBox();
        /// <summary>部署横の任意役職（ふりがな Role とは別）。Titles 付き形式のみ表示。</summary>
        readonly ComboBox jobTitle = new ComboBox();
        /// <summary>「名前のみ」（期生の丸数字・社員番号を印字しない）。NameOnlyOption の形式のみ表示。</summary>
        readonly CheckBox nameOnly = new CheckBox();
        readonly Label jobTitleLabel = new Label();
        readonly Label sampleColor = new Label();
        /// <summary>先方から指定の形式向け。タスク登録時の発行色（プリンター見出しの直上）。</summary>
        readonly Label clientColorLabel = new Label();
        readonly ComboBox clientColor = new ComboBox();
        // 一覧にない部署を入力したときだけ部署欄の下に出すラベル色（毎回選ぶ・記憶しない）
        readonly Label deptColorLabel = new Label();
        readonly ComboBox deptColor = new ComboBox();
        bool deptColorUpdating;
        string deptColorFor = "";
        /// <summary>ラベル色コンボの中身（cohort / manual / dept / 空）。形式が変わるまで選び直さない。</summary>
        string deptColorMode = "";
        int clientColorSlot;
        // 色帯は最大6枚（3行×2列）。5色凡例を表示するため4枚から拡張。
        readonly Label[] colorLegend = {new Label(),new Label(),new Label(),new Label(),new Label(),new Label()};
        readonly System.Collections.Generic.List<Control> footerControls=new System.Collections.Generic.List<Control>();
        int legendHeight;
        int emphasisStart=-1, emphasisLength;
        readonly Button emphasize=new Button(), clearEmphasis=new Button();
        readonly Label emphasisGuide=new Label();
        readonly ComboBox digits = new ComboBox();
        readonly ComboBox customers = new ComboBox(), formats = new ComboBox();
        bool selecting;
        /// <summary>顧客コンボの項目を query で絞り込み（空なら全件）。入力中の文字とキャレットを維持する。</summary>
        void FillCustomerItems(string query) {
            string typed=customers.Text; int caret=customers.SelectionStart;
            bool prev=selecting; selecting=true;
            customers.BeginUpdate();
            customers.Items.Clear();
            foreach(string n in LabelCatalog.SortedCustomers())
                if(UserSettings.Matches(n,query)) customers.Items.Add(n);
            customers.EndUpdate();
            customers.Text=typed;
            if(caret>=0 && caret<=typed.Length) customers.SelectionStart=caret;
            selecting=prev;
        }
        /// <summary>顧客コンボの選択をラベル形式・入力欄へ反映（SelectedIndexChanged 本体）。kinds が同値でも SwitchKind する。</summary>
        void ApplyCustomerSelection() {
            if(SelectedCustomerIndex<0) return;
            int customer=SelectedCustomerIndex;
            if(LabelCatalog.IsHiddenCustomer(customer)) return;
            int[] ids=LabelCatalog.ForCustomer(customer);
            if(ids.Length==0) return;
            int fmt=lastFormats[customer];
            if(fmt<0 || fmt>=ids.Length) fmt=0;
            int next=ids[fmt];
            if(kinds.SelectedIndex!=next) kinds.SelectedIndex=next;
            else SwitchKind();
            Safe(delegate {preferences.Visit(customers.Text);});
        }
        /// <summary>Enter：絞り込み先頭（または完全一致）を確定し、内容切替のうえフォーカスとキャレットを顧客欄に残す。</summary>
        void CommitCustomerOnEnter() {
            if(selecting) return;
            string typed=customers.Text??"";
            string match=null;
            int kept=SelectedCustomerIndex;
            if(kept>=0) match=LabelCatalog.Customers[kept];
            else {
                FillCustomerItems(typed);
                if(customers.Items.Count>0) match=customers.Items[0].ToString();
            }
            try {
                if(customers.DroppedDown) customers.DroppedDown=false;
            } catch { }
            if(match!=null) {
                FillCustomerItems("");
                // FillCustomerItems 内の Text 復元で既に同項目が選ばれていると SelectedIndexChanged が飛ばない。
                // 表示の選択は selecting 中に済ませ、内容切替は必ず ApplyCustomerSelection で行う。
                selecting=true;
                try { customers.SelectedItem=match; }
                finally { selecting=false; }
                ApplyCustomerSelection();
            } else if(active>=0) SelectedCustomerIndex=LabelCatalog.Items[active].Customer;
            // ドロップダウン閉鎖後にフォーカス／キャレットを戻す（消えないようにする）
            BeginInvoke(new Action(delegate {
                if(customers.IsDisposed) return;
                customers.Focus();
                string text=customers.Text??"";
                customers.SelectionStart=text.Length;
                customers.SelectionLength=0;
            }));
        }
        int SelectedCustomerIndex {
            get { return Array.IndexOf(LabelCatalog.Customers,customers.Text); }
            set {
                FillCustomerItems("");
                customers.SelectedItem=value<0?null:LabelCatalog.Customers[value];
            }
        }
        int[] lastFormats=new int[LabelCatalog.Customers.Length];
        readonly TextBox header = new TextBox(), role = new TextBox(), person = new TextBox(), number = new TextBox();
        // SeparateNameLines の形式だけ下段を別欄にする。保存値は person に結合、LowerName に下段。
        readonly TextBox lowerPerson = new TextBox();
        readonly Label lowerPersonLabel = new Label();
        readonly NumericUpDown lowerPersonFont = new NumericUpDown();
        readonly Label lowerPersonFontUnit = new Label();
        // CompanyCodeName だけ番号を3欄にする。ハイフンはラベル。保存値は number に「1-3-6」。
        readonly TextBox numberPart1 = new TextBox(), numberPart2 = new TextBox(), numberPart3 = new TextBox();
        readonly Label codeHyphen1 = new Label(), codeHyphen2 = new Label();
        const int CodePartWidth = 60, CodeHyphenWidth = 20;
        readonly Label headerLabel = new Label(), roleLabel = new Label(), status = new Label(), guide = new Label();
        readonly Label formatMemo = new Label();
        readonly ToolTip formatMemoTip = new ToolTip();
        readonly Label smallPlacement = new Label(), largePlacement = new Label(), garmentSummary = new Label();
        readonly Label personLabel = new Label(), numberLabel = new Label(), personSpaceNote = new Label();
        readonly NumericUpDown headerFont = new NumericUpDown(), roleFont = new NumericUpDown(), personFont = new NumericUpDown(), numberFont = new NumericUpDown();
        readonly Label headerFontUnit = new Label(), roleFontUnit = new Label(), personFontUnit = new Label(), numberFontUnit = new Label();
        readonly Font placementBold = new Font("Yu Gothic UI",10,FontStyle.Bold);
        int garmentSummarySlot;
        readonly NumericUpDown copies = new NumericUpDown();
        Label copiesCaption;
        Button addTaskButton;
        readonly DataGridView pairGrid = new DataGridView();
        readonly Button pairAddRow = new Button();
        readonly System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<DeptNamePairEntry>> pairByKind = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<DeptNamePairEntry>>();
        System.Collections.Generic.List<DeptNamePairEntry> pairSlots;
        int pairPage;
        // 固定レイアウト（リサイズ／均一スケールなし）。高さ優先で余白を確保し、右上ボタンとプレビューの重なりを避ける。
        const int FormClientWidth = 1102, FormClientHeight = 760;
        const int FieldWidth = 220, FontBoxLeft = 238, FontBoxWidth = 48, FontUnitLeft = 288;
        const int LeftX = 16, PreviewX = 340, PreviewWidth = 450;
        const int GenericLeft = 800, GenericWidth = 144;
        const int PreviewTop = 36, PreviewHeight = 240;
        const int SampleCaptionTop = 286, SampleTop = 304, SampleHeight = 80;
        const int SampleNoteLeft = 510, SampleColorTop = 388;
        // プリンター行の下端＋余白のあとに帯を置く（部数スピナーの下端クリップ防止）。
        // 顧客〜形式〜会社名の余白拡大分だけ帯以降も下げる。
        const int LegendTop = 456, BandTop = 516, GuideTop = 568, ButtonTop = 620, StatusTop = 676;

        readonly PictureBox preview = new PictureBox();
        readonly PictureBox sample = new PictureBox();
        readonly PrintDocument document = new PrintDocument();
        LabelData[] drafts = new LabelData[LabelCatalog.Items.Length];
        readonly Label sourceStatus = new Label();
        bool isPrinting;
        NameSourceFetchResult lastSourceResult;
        int active = -1;
        bool changing;
        /// <summary>大名前ラベルへ自動で切り替える前のプリンター。切り替えていないときは null。起動のたびに null（保存しない）。</summary>
        string printerBeforeAuto;
        static Label Caption(string s, int x, int y) { return new Label {Text=s,Left=x,Top=y,Width=280,Height=18}; }
        // ラベルは欄より低くし、会社名などでラベル背景が TextBox を覆って潰れて見えるのを防ぐ。
        // 入力行は PreferredHeight 後も見出しと枠が被らないよう、行間を広めに取る。
        const int FieldHeight = 26, LabelFieldHeight = 18;
        const int CaptionToField = 20, AfterFieldGap = 10, AfterPersonToNote = 8, AfterNoteGap = 14;
        // 顧客コンボ下→ラベル形式、ラベル形式下→会社名の余白（詰まり解消）。
        const int AfterCustomerGap = 14, AfterFormatGap = 14;
        const int CustomerCaptionTop = 6, CustomerFieldTop = 22;
        const int FormatCaptionTop = CustomerFieldTop + FieldHeight + AfterCustomerGap; // 62
        const int FormatFieldTop = FormatCaptionTop + CaptionToField; // 82
        const int HeaderLabelTop = FormatFieldTop + FieldHeight + AfterFormatGap; // 122
        const int HeaderFieldTop = HeaderLabelTop + CaptionToField; // 142
        const int RoleLabelTop = HeaderFieldTop + FieldHeight + AfterFieldGap; // 178
        const int RoleFieldTop = RoleLabelTop + CaptionToField; // 198
        const int PersonLabelTop = RoleFieldTop + FieldHeight + AfterFieldGap; // 234
        const int PersonFieldTop = PersonLabelTop + CaptionToField; // 254
        const int PersonNoteTop = PersonFieldTop + FieldHeight + AfterPersonToNote; // 288
        const int NumberLabelTop = PersonNoteTop + 14 + AfterNoteGap; // 316
        const int NumberFieldTop = NumberLabelTop + CaptionToField; // 336
        const int ExtraRowTop = NumberFieldTop + FieldHeight + AfterFieldGap; // 372（桁数／強調）
        void Field(Control c, int x, int y, int width) {
            int h = (c is Label) ? LabelFieldHeight : FieldHeight;
            c.SetBounds(x,y,width,h); Controls.Add(c);
        }
        readonly UserSettings preferences;
readonly Label offsetSummary=new Label(); PrintOffset temporaryOffset;
string OffsetKeyFor(int kind) { var spec=LabelCatalog.Items[kind]; return document.PrinterSettings.PrinterName+"|"+(spec.SettingsIdentity!=""?spec.SettingsIdentity:LabelCatalog.Customers[spec.Customer]+"|"+spec.Format+"|"+spec.Small+"|"+spec.Placement); }
string OffsetKey { get { return OffsetKeyFor(active); } }
PrintOffset CurrentOffset() { return temporaryOffset??preferences.Get(OffsetKey); }
public MainForm(string settingsFile)
        {
            preferences=new UserSettings(settingsFile);
            // 破損・不正設定の退避復旧時のみ通知（未作成の通常初回起動では出さない）
            if(preferences.RecoveredFromCorrupt) {
                string detail=string.IsNullOrEmpty(preferences.BrokenBackupPath)?"":"\r\n\r\n退避ファイル:\r\n"+preferences.BrokenBackupPath;
                MessageBox.Show("設定ファイルを読めなかったため、退避して初期設定で起動しました。"+detail,"設定の読み込み",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
            for(int i=0;i<drafts.Length;i++) drafts[i]=new LabelData {Header=LabelCatalog.Items[i].Heading};
            Text = "統合ネームラベル"+(AutoUpdater.CurrentLabel==""?"":" "+AutoUpdater.CurrentLabel); Font = new Font("Yu Gothic UI", 9);
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(FormClientWidth, FormClientHeight);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            Label customerCaption=Caption("顧客",LeftX,CustomerCaptionTop);customerCaption.Width=80;Controls.Add(customerCaption); Field(customers,LeftX,CustomerFieldTop,300);
            Button generic=new Button {Text="汎用ラベル"}; Field(generic,GenericLeft,CustomerCaptionTop,GenericWidth);
            generic.Click+=delegate {using(GenericLabelForm dlg=new GenericLabelForm(preferences)) dlg.ShowDialog(this); UpdatePreview();};
            Button releaseNotes=new Button {Text="更新内容"}; Field(releaseNotes,GenericLeft,CustomerCaptionTop+FieldHeight+4,GenericWidth);
            releaseNotes.Click+=delegate { ReleaseNotes.Show(this); };
            Button reloadSource=new Button {Text="再読み込み"}; Field(reloadSource,GenericLeft,CustomerCaptionTop+(FieldHeight+4)*2,GenericWidth);
            reloadSource.Click+=delegate { ReloadNameSource(); };
            Button changeApiKey=new Button {Text="APIキー変更"}; Field(changeApiKey,GenericLeft,CustomerCaptionTop+(FieldHeight+4)*3,GenericWidth);
            changeApiKey.Click+=delegate { ChangeApiKeyAndReload(); };
            sourceStatus.SetBounds(GenericLeft, CustomerCaptionTop+(FieldHeight+4)*4+4, GenericWidth, 68);
            sourceStatus.Font=new Font("Yu Gothic UI", 8f);
            sourceStatus.ForeColor=Color.FromArgb(60, 80, 65);
            Controls.Add(sourceStatus);
            // メイン顧客欄：DropDown で直接入力し、Matches（名前・読み）で候補を絞る（別ダイアログ不要）
            formats.DropDownStyle=ComboBoxStyle.DropDownList;
            customers.DropDownStyle=ComboBoxStyle.DropDown;
            customers.AutoCompleteMode=AutoCompleteMode.None; customers.AutoCompleteSource=AutoCompleteSource.None;
            FillCustomerItems("");
            customers.MaxDropDownItems=20; customers.IntegralHeight=false; customers.DropDownHeight=320;
            kinds.DropDownStyle = printers.DropDownStyle = papers.DropDownStyle = ComboBoxStyle.DropDownList;
            PopulateKindsCombo();
            formats.DropDownWidth=480;
            Controls.Add(Caption("ラベル形式",LeftX,FormatCaptionTop)); Field(formats,LeftX,FormatFieldTop,300);
            formatMemo.Left=LeftX; formatMemo.Top=FormatFieldTop+FieldHeight+4; formatMemo.Width=300; formatMemo.Height=18;
            formatMemo.AutoSize=false; formatMemo.AutoEllipsis=true;
            formatMemo.Font=new Font("Yu Gothic UI", 8.5f);
            formatMemo.ForeColor=Color.FromArgb(40, 72, 112);
            formatMemo.Visible=false;
            Controls.Add(formatMemo);
            formatMemoTip.AutoPopDelay=15000; formatMemoTip.InitialDelay=300; formatMemoTip.ReshowDelay=100; formatMemoTip.ShowAlways=true;
            headerLabel.Text="会社名 / 部署"; Field(headerLabel,LeftX,HeaderLabelTop,300); Field(header,LeftX,HeaderFieldTop,FieldWidth);
            // 部署は一覧から選ぶほか直接入力も可（入力中は一覧から候補を表示）
            department.DropDownStyle=ComboBoxStyle.DropDown; department.AutoCompleteMode=AutoCompleteMode.SuggestAppend; department.AutoCompleteSource=AutoCompleteSource.ListItems; department.MaxLength=40; Field(department,LeftX,HeaderFieldTop,FieldWidth); department.Visible=false;
            colorDepartment.DropDownStyle=ComboBoxStyle.DropDownList; Field(colorDepartment,LeftX,HeaderFieldTop,FieldWidth); colorDepartment.Visible=false;
            deptColorLabel.Text="ラベル色（一覧にない部署・タスク追加時に必要）"; Field(deptColorLabel,LeftX,RoleLabelTop,320); deptColorLabel.Visible=false;
            deptColor.DropDownStyle=ComboBoxStyle.DropDownList; deptColor.Items.AddRange(LabelCatalog.AllLabelColors()); Field(deptColor,LeftX,RoleFieldTop,FieldWidth); deptColor.Visible=false;
            jobTitleLabel.Text="役職（任意）"; Field(jobTitleLabel,LeftX,RoleLabelTop,300); jobTitleLabel.Visible=false;
            jobTitle.DropDownStyle=ComboBoxStyle.DropDownList; Field(jobTitle,LeftX,RoleFieldTop,FieldWidth); jobTitle.Visible=false;
            roleLabel.Text="役職"; Field(roleLabel,LeftX,RoleLabelTop,300); Field(role,LeftX,RoleFieldTop,FieldWidth);
            personLabel.Text="名前"; Field(personLabel,LeftX,PersonLabelTop,300); Field(person,LeftX,PersonFieldTop,FieldWidth); person.MaxLength=20;
            lowerPersonLabel.Text="下段"; Field(lowerPersonLabel,LeftX,PersonNoteTop,300); Field(lowerPerson,LeftX,PersonNoteTop,FieldWidth); lowerPerson.MaxLength=20;
            lowerPersonLabel.Visible=lowerPerson.Visible=false;
            // 氏名欄の直下。既存の全角→半角変換（Current / LabelRenderer）と同じ趣旨。
            personSpaceNote.Text="※全角スペースも半角スペースとして出力されます";
            personSpaceNote.ForeColor=Color.FromArgb(80,80,80);
            Field(personSpaceNote,LeftX,PersonNoteTop,300); personSpaceNote.Height=14;
            numberLabel.Text="社員番号（コードに変換する内容）"; Field(numberLabel,LeftX,NumberLabelTop,300); Field(number,LeftX,NumberFieldTop,FieldWidth);
            numberPart1.MaxLength=numberPart2.MaxLength=numberPart3.MaxLength=LabelCatalog.CompanyCodePartMaxLength;
            numberPart1.ImeMode=numberPart2.ImeMode=numberPart3.ImeMode=ImeMode.Disable;
            codeHyphen1.Text=codeHyphen2.Text="-";
            codeHyphen1.AutoSize=codeHyphen2.AutoSize=false;
            codeHyphen1.TextAlign=codeHyphen2.TextAlign=ContentAlignment.MiddleCenter;
            int codeX=LeftX;
            Field(numberPart1,codeX,NumberFieldTop,CodePartWidth); codeX+=CodePartWidth;
            Field(codeHyphen1,codeX,NumberFieldTop,CodeHyphenWidth); codeX+=CodeHyphenWidth;
            Field(numberPart2,codeX,NumberFieldTop,CodePartWidth); codeX+=CodePartWidth;
            Field(codeHyphen2,codeX,NumberFieldTop,CodeHyphenWidth); codeX+=CodeHyphenWidth;
            Field(numberPart3,codeX,NumberFieldTop,CodePartWidth);
            numberPart1.Visible=numberPart2.Visible=numberPart3.Visible=false;
            codeHyphen1.Visible=codeHyphen2.Visible=false;
            numberPart1.TextChanged+=OnCompanyCodePartChanged;
            numberPart2.TextChanged+=OnCompanyCodePartChanged;
            numberPart3.TextChanged+=OnCompanyCodePartChanged;
            numberPart1.KeyPress+=DigitOnlyKeyPress;
            numberPart2.KeyPress+=DigitOnlyKeyPress;
            numberPart3.KeyPress+=DigitOnlyKeyPress;
            nameOnly.Text="名前のみ（期生の丸数字・社員番号を印字しない）"; Field(nameOnly,LeftX,ExtraRowTop,320); nameOnly.Visible=false;
            SetupFontBox(headerFont, headerFontUnit); SetupFontBox(roleFont, roleFontUnit); SetupFontBox(personFont, personFontUnit); SetupFontBox(numberFont, numberFontUnit);
            SetupFontBox(lowerPersonFont, lowerPersonFontUnit);
            headerFont.Top=HeaderFieldTop; headerFontUnit.Top=HeaderFieldTop;
            roleFont.Top=RoleFieldTop; roleFontUnit.Top=RoleFieldTop;
            personFont.Top=PersonFieldTop; personFontUnit.Top=PersonFieldTop;
            lowerPersonFont.Top=PersonNoteTop; lowerPersonFontUnit.Top=PersonNoteTop;
            lowerPersonFont.Visible=lowerPersonFontUnit.Visible=false;
            numberFont.Top=NumberFieldTop; numberFontUnit.Top=NumberFieldTop;
            digits.DropDownStyle=ComboBoxStyle.DropDownList; digits.Items.AddRange(new object[]{"数字4桁（Y含め5文字）","数字5桁（Y含め6文字）"}); Field(digits,LeftX,ExtraRowTop,300); digits.SelectedIndex=0;
            Controls.Add(Caption("ラベルの内容（拡大表示）",PreviewX,6));
            preview.SetBounds(PreviewX,PreviewTop,PreviewWidth,PreviewHeight); preview.BackColor=Color.White; preview.BorderStyle=BorderStyle.FixedSingle;
            preview.SizeMode=PictureBoxSizeMode.Zoom; Controls.Add(preview);
            Controls.Add(Caption("完成見本（サンプル）",PreviewX,SampleCaptionTop));
            sample.SetBounds(PreviewX,SampleTop,160,SampleHeight); sample.BackColor=Color.White; sample.BorderStyle=BorderStyle.FixedSingle;
            sample.SizeMode=PictureBoxSizeMode.Zoom; Controls.Add(sample);
            Label sampleNote=new Label {Text="見本の名前・番号は印刷されません。\r\n表示・印刷時、全角スペースはすべて半角に変換します。\r\n各入力欄右のptでサイズを変更できます。\r\n未変更時はカタログ／自動調整の既定のままです。",Left=SampleNoteLeft,Top=SampleTop,Width=FormClientWidth-SampleNoteLeft-16,Height=SampleHeight};
            Controls.Add(sampleNote);
            sampleColor.SetBounds(SampleNoteLeft,SampleColorTop,FormClientWidth-SampleNoteLeft-16,20); sampleColor.TextAlign=ContentAlignment.MiddleLeft; Controls.Add(sampleColor);
            // 期生色帯は見本の下・プリンター欄の上。表示時だけ footer を押し下げて重なりを防ぐ。
            for(int n=0;n<colorLegend.Length;n++) { colorLegend[n].SetBounds(LeftX+(n%2)*460,LegendTop+(n/2)*36,450,34); colorLegend[n].BorderStyle=BorderStyle.FixedSingle; colorLegend[n].Padding=new Padding(4,1,0,0); colorLegend[n].Visible=false; Controls.Add(colorLegend[n]); }
            const int printerFieldTop = LegendTop + CaptionToField;
            Controls.Add(Caption("プリンター",LeftX,LegendTop)); Field(printers,LeftX,printerFieldTop,400);
            Controls.Add(Caption("用紙サイズ",430,LegendTop)); Field(papers,430,printerFieldTop,280);
            copiesCaption=Caption("部数",730,LegendTop); Controls.Add(copiesCaption); Field(copies,730,printerFieldTop,90); copies.Minimum=1; copies.Maximum=30; copies.Value=1;
            EnsurePreferredHeight(copies);
            // 貼り付け先帯の直上。高さ0で開始し、複数形式時だけ UpdateGarmentSummary で押し広げ。
            garmentSummary.SetBounds(LeftX,BandTop,FormClientWidth-24,0); garmentSummary.Visible=false;
            garmentSummary.Padding=new Padding(6,2,0,0); garmentSummary.BackColor=Color.FromArgb(232,245,220);
            smallPlacement.SetBounds(LeftX,BandTop,FormClientWidth-24,22); largePlacement.SetBounds(LeftX,BandTop+22,FormClientWidth-24,22);
            Controls.Add(garmentSummary); Controls.Add(smallPlacement); Controls.Add(largePlacement);
            guide.SetBounds(LeftX,GuideTop,FormClientWidth-24,40); guide.BackColor=Color.White; guide.BorderStyle=BorderStyle.FixedSingle; guide.Padding=new Padding(6,2,0,0); Controls.Add(guide);
            // 先方指定色：プリンター見出しの直上（表示時だけプリンター以降を押し下げ）。footer には入れず個別配置。
            clientColorLabel.Text="色（先方指定・タスク用）"; clientColorLabel.Visible=false;
            clientColorLabel.SetBounds(LeftX,LegendTop,160,18); Controls.Add(clientColorLabel);
            clientColor.Visible=false; clientColor.MaxLength=20;
            clientColor.SetBounds(LeftX+170,LegendTop,200,FieldHeight); Controls.Add(clientColor);
            Button page = new Button {Text="用紙・方向設定"}, proof = new Button {Text="印刷プレビュー"}, print = new Button {Text="印刷"};
            addTaskButton = new Button {Text="タスクに追加"}; Button addTask = addTaskButton, openTasks = new Button {Text="タスク一覧"};
            Button printerSetup = new Button {Text="プリンター設定"};
            // 印刷プレビューの右隣にプリンター設定。重なる印字位置調整以降は142px右へ（右端の余白20は従来どおり）。
            Field(page,LeftX,ButtonTop,150); Field(proof,172,ButtonTop,130); Field(printerSetup,312,ButtonTop,130);
            Field(addTask,822,ButtonTop,150); addTask.Height=36;
            Field(print,982,ButtonTop,100); print.Height=36;
            Button adjust=new Button {Text="印字位置調整"};Field(adjust,452,ButtonTop,130);offsetSummary.SetBounds(592,ButtonTop,120,36);Controls.Add(offsetSummary);adjust.Click+=delegate {Safe(OpenOffset);};
            Field(openTasks,722,ButtonTop,90);
            status.SetBounds(LeftX,StatusTop,FormClientWidth-24,36); Controls.Add(status);
            // 色帯自体は押し下げ対象外（LegendTop に固定し、プリンター以降だけ動かす）
            foreach(Control control in Controls) {
                if(control.Top<LegendTop) continue;
                if(control==clientColor || control==clientColorLabel) continue;
                bool legend=false;
                for(int n=0;n<colorLegend.Length;n++) if(control==colorLegend[n]) { legend=true; break; }
                if(!legend) footerControls.Add(control);
            }
            person.HideSelection=false;
            emphasize.Text="選択部分を大きく"; Field(emphasize,LeftX,ExtraRowTop,170);
            clearEmphasis.Text="解除"; Field(clearEmphasis,188,ExtraRowTop,80);
            emphasisGuide.SetBounds(LeftX,ExtraRowTop+FieldHeight+4,280,30); Controls.Add(emphasisGuide);
            emphasize.Click+=delegate { SetEmphasis(); };
            clearEmphasis.Click+=delegate { emphasisStart=-1; emphasisLength=0; UpdateEmphasisGuide(); UpdatePreview(); };
            person.TextChanged+=delegate { if(!changing) { emphasisStart=-1; emphasisLength=0; UpdateEmphasisGuide(); } };
            customers.SelectedIndexChanged += delegate {
                if(selecting || SelectedCustomerIndex<0) return;
                ApplyCustomerSelection();
            };
            // 打ち込み中：ドロップダウン候補を一致顧客だけに更新（読み・全半角可）
            customers.TextUpdate += delegate {
                if(selecting) return;
                string q=customers.Text;
                FillCustomerItems(q);
                if(q.Length==0 || customers.Items.Count==0) return;
                // 既に開いていれば Fill だけでよい（DroppedDown の再設定はしない）。
                if(customers.DroppedDown) return;
                // TextUpdate（キー入力でマウスが隠れた直後）内で同期 DroppedDown=true すると、
                // 矢印がクリックまで戻らない WinForms 既知問題がある。
                // #57 の同期 Cursor.Current ではユーザー環境で未解消だったため、
                // 展開だけメッセージループへ遅延（BeginInvoke）する。ShowCursor 反復はしない。
                BeginInvoke(new Action(delegate {
                    if(customers.IsDisposed || selecting) return;
                    if(customers.Items.Count==0 || customers.DroppedDown) return;
                    try {
                        string typed=customers.Text; int caret=customers.SelectionStart;
                        selecting=true;
                        customers.DroppedDown=true;
                        customers.Text=typed;
                        if(caret>=0 && caret<=typed.Length) customers.SelectionStart=caret;
                        Cursor.Current=Cursors.Default;
                    } catch { } finally { selecting=false; }
                }));
            };
            // Enter をダイアログキーにせず受け取り、先頭候補を確定（フォーカス維持）
            customers.PreviewKeyDown += delegate(object sender, PreviewKeyDownEventArgs e) {
                if(e.KeyCode==Keys.Enter) e.IsInputKey=true;
            };
            customers.KeyDown += delegate(object sender, KeyEventArgs e) {
                if(e.KeyCode!=Keys.Enter) return;
                e.Handled=true; e.SuppressKeyPress=true;
                CommitCustomerOnEnter();
            };
            // クリック等で開いたとき、確定済み顧客なら全件を見せる（TextUpdate中は絞り込みを維持）
            customers.DropDown += delegate {
                if(selecting || SelectedCustomerIndex<0) return;
                FillCustomerItems("");
            };
            // 右クリック：表示中の全顧客（検索と同じ並び順・非表示顧客は除外）を一覧し、クリックで検索選択と同じく切替。
            // 軽量化：項目は一覧が変わったときだけ作り直し、開くたびにはチェック印だけ更新する。
            var customerMenu=new ContextMenuStrip();
            customerMenu.ShowImageMargin=false; customerMenu.ShowCheckMargin=true;
            customerMenu.MaximumSize=new Size(0,Math.Max(200,Screen.PrimaryScreen.WorkingArea.Height*2/3));
            string menuKey=null;
            customerMenu.Opening += delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                string[] names=LabelCatalog.SortedCustomers();
                string key=string.Join("\n",names);
                if(key!=menuKey) {
                    var items=new ToolStripItem[names.Length];
                    for(int i=0;i<names.Length;i++) {
                        string name=names[i];
                        var item=new ToolStripMenuItem(name);
                        item.Click += delegate { FillCustomerItems(""); customers.SelectedItem=name; };
                        items[i]=item;
                    }
                    customerMenu.SuspendLayout();
                    customerMenu.Items.Clear();
                    customerMenu.Items.AddRange(items);
                    customerMenu.ResumeLayout(false);
                    menuKey=key;
                }
                string current=customers.Text;
                foreach(ToolStripItem it in customerMenu.Items) { var mi=it as ToolStripMenuItem; if(mi!=null) mi.Checked=mi.Text==current; }
                e.Cancel=customerMenu.Items.Count==0;
            };
            // マウスホイールで上下スクロール（上下スクロールボタンと同じ内部処理を呼ぶ）。
            // 内部処理は「最後の顧客が一番上に来るまで」進んでしまい下に空欄ができるため、最後の顧客が下端に見えたら止める。
            System.Reflection.MethodInfo menuScroll=typeof(ToolStripDropDownMenu).GetMethod("ScrollInternal",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,new Type[]{typeof(bool)},null);
            customerMenu.MouseWheel += delegate(object sender,MouseEventArgs e) {
                if(menuScroll==null || e.Delta==0 || customerMenu.Items.Count==0) return;
                bool up=e.Delta>0;
                int steps=Math.Max(1,Math.Abs(e.Delta)/120)*3;
                try {
                    for(int i=0;i<steps;i++) {
                        Rectangle view=customerMenu.DisplayRectangle;
                        if(up) { if(customerMenu.Items[0].Bounds.Top>=view.Top) break; }
                        else { if(customerMenu.Items[customerMenu.Items.Count-1].Bounds.Bottom<=view.Bottom) break; }
                        menuScroll.Invoke(customerMenu,new object[]{up});
                    }
                } catch { }
            };
            customerMenu.Opened += delegate { customerMenu.Focus(); };
            customers.ContextMenuStrip=customerMenu;
            // 未確定入力のままフォーカスが外れたら一致顧客へ寄せる（なければ現在形式の顧客へ戻す）
            customers.Leave += delegate {
                if(selecting) return;
                int kept=SelectedCustomerIndex;
                if(kept>=0) { FillCustomerItems(""); customers.SelectedItem=LabelCatalog.Customers[kept]; return; }
                string typed=customers.Text; string match=null;
                if(!string.IsNullOrEmpty(typed))
                    foreach(string n in LabelCatalog.SortedCustomers())
                        if(UserSettings.Matches(n,typed)) { match=n; break; }
                if(match!=null) { FillCustomerItems(""); customers.SelectedItem=match; }
                else if(active>=0) SelectedCustomerIndex=LabelCatalog.Items[active].Customer;
            };
            formats.SelectedIndexChanged += delegate {
                if(selecting || SelectedCustomerIndex<0 || formats.SelectedIndex<0) return;
                lastFormats[SelectedCustomerIndex]=formats.SelectedIndex;
                kinds.SelectedIndex=LabelCatalog.ForCustomer(SelectedCustomerIndex)[formats.SelectedIndex];
            };
            kinds.SelectedIndexChanged += delegate { SwitchKind(); };
            digits.SelectedIndexChanged += delegate { if(!changing && active>=0 && active<2) { UpdateNumberGuide(); RefreshUnsetFontDefaults(); Safe(UpdateSample); UpdatePreview(); } };
            department.SelectedIndexChanged += delegate { if(!changing) {if(active>=0 && LabelCatalog.Items[active].ColorFromDepartment){UpdateNumberGuide();Safe(UpdateSample);}UpdatePreview();} };
            colorDepartment.SelectedIndexChanged += delegate { if(!changing && active>=0) { UpdateNumberGuide(); Safe(UpdateSample); UpdatePreview(); } };
            // 直接入力中（一覧の項目が未確定）も色・プレビューを更新する。一覧から選んだときは SelectedIndexChanged 側で更新済み。
            department.TextChanged += delegate { if(changing || active<0 || department.SelectedIndex>=0) return; UpdateNumberGuide(); Safe(UpdateSample); UpdatePreview(); };
            colorDepartment.TextChanged += delegate { if(changing || active<0 || colorDepartment.SelectedIndex>=0 || colorDepartment.DropDownStyle!=ComboBoxStyle.DropDown) return; UpdateNumberGuide(); Safe(UpdateSample); UpdatePreview(); };
            deptColor.SelectedIndexChanged += delegate { if(changing || deptColorUpdating || active<0) return; UpdateNumberGuide(); Safe(UpdateSample); UpdatePreview(); };
            foreach (TextBox box in new TextBox[] {header,role,person,lowerPerson}) box.TextChanged += delegate { if(!changing) { if(active>=0 && (LabelCatalog.Items[active].Layout=="CohortName" || LabelCatalog.Items[active].Layout=="DeptOnly")) {UpdateNumberGuide(); Safe(UpdateSample);} RefreshUnsetFontDefaults(); UpdatePreview(); } };
            number.TextChanged += delegate {
                if(changing) return;
                if(active>=0 && LabelCatalog.Items[active].Layout=="CompanyCodeName") SyncCompanyCodePartsFromNumber();
                if(active>=0 && (LabelCatalog.Items[active].Layout=="CohortName" || LabelCatalog.Items[active].Layout=="DeptOnly")) {UpdateNumberGuide(); Safe(UpdateSample);}
                RefreshUnsetFontDefaults(); UpdatePreview();
            };
            nameOnly.CheckedChanged += delegate { if(!changing && active>=0) { drafts[active].NameOnly=nameOnly.Checked; UpdatePreview(); } };
            jobTitle.SelectedIndexChanged += delegate { if(!changing) { if(active>=0) drafts[active].Title=jobTitle.Text??""; UpdatePreview(); } };
            headerFont.ValueChanged += delegate { if(changing || active<0) return; drafts[active].HeaderFontSet=true; drafts[active].HeaderFontPt=(float)headerFont.Value; UpdatePreview(); };
            roleFont.ValueChanged += delegate { if(changing || active<0) return; drafts[active].RoleFontSet=true; drafts[active].RoleFontPt=(float)roleFont.Value; UpdatePreview(); };
            personFont.ValueChanged += delegate { if(changing || active<0) return; drafts[active].PersonFontSet=true; drafts[active].PersonFontPt=(float)personFont.Value; UpdatePreview(); };
            lowerPersonFont.ValueChanged += delegate { if(changing || active<0) return; drafts[active].LowerNameFontSet=true; drafts[active].LowerNameFontPt=(float)lowerPersonFont.Value; UpdatePreview(); };
            numberFont.ValueChanged += delegate { if(changing || active<0) return; drafts[active].NumberFontSet=true; drafts[active].NumberFontPt=(float)numberFont.Value; UpdatePreview(); };
            printers.SelectedIndexChanged += delegate { SelectPrinter(); };
            papers.SelectedIndexChanged += delegate { if(!changing && papers.SelectedItem != null) { document.DefaultPageSettings.PaperSize=(PaperSize)papers.SelectedItem; UpdatePreview(); } };
            page.Click += delegate { Safe(delegate { using(PageSetupDialog dlg = new PageSetupDialog {Document=document,EnableMetric=true}) { dlg.ShowDialog(this); SyncPrinter(); } }); };
            proof.Click += delegate { if(Check()) Safe(delegate { if(IsActivePair()) document.PrinterSettings.Copies=1; using(PrintPreviewDialog dlg = new PrintPreviewDialog {Document=document,Width=1050,Height=760}) dlg.ShowDialog(this); }); };
            printerSetup.Click += delegate { Safe(delegate { OpenPrinterDriverSettings(printerSetup); }); };
            print.Click += delegate { if(Check()) Safe(delegate { isPrinting=true; print.Enabled=false; printerSetup.Enabled=false; try { if(IsActivePair()) { RememberPairInputs(); document.PrinterSettings.Copies=1; } else document.PrinterSettings.Copies=(short)copies.Value; document.Print(); status.Text="印刷データをプリンターへ送信しました。"; } finally { print.Enabled=true; printerSetup.Enabled=true; isPrinting=false; } }); };
            addTask.Click += delegate { Safe(AddCurrentToBatchTasks); };
            openTasks.Click += delegate { Safe(OpenBatchTasks); };
            document.BeginPrint += delegate { pairSlots=null; pairPage=0; };
            document.PrintPage += PrintPage;
            SetupPairGrid();
            // 既に SelectedIndex==0 だと SelectedIndexChanged が飛ばず SwitchKind 未実行のまま起動することがある
            kinds.SelectedIndex=0;
            if(active<0) SwitchKind();
            Safe(delegate { foreach(string p in PrinterSettings.InstalledPrinters) printers.Items.Add(p); SyncPrinter(true); });
            FormClosed += delegate { if(preview.Image!=null) preview.Image.Dispose(); if(sample.Image!=null) sample.Image.Dispose(); document.Dispose(); placementBold.Dispose(); };
            // 固定サイズ。起動直後から緑／青帯を出し、入力欄の PreferredHeight と行間を整える。
            if(active>=0) UpdateNumberGuide();
            NormalizeInputHeights();
            if(active>=0) { LayoutInputStack(LabelCatalog.Items[active]); UpdateFontControls(); }
            BringInputRowsToFront();
            garmentSummary.BringToFront();
            smallPlacement.BringToFront();
            largePlacement.BringToFront();
            bool startupPlacementSynced=false;
            Shown += delegate {
                if(startupPlacementSynced || active<0) return;
                startupPlacementSynced=true;
                UpdateNumberGuide();
                NormalizeInputHeights();
                LayoutInputStack(LabelCatalog.Items[active]);
                UpdateFontControls();
                BringInputRowsToFront();
                garmentSummary.BringToFront();
                smallPlacement.BringToFront();
                largePlacement.BringToFront();
            };
        }
        void EnsurePreferredHeight(Control c) {
            TextBoxBase tb = c as TextBoxBase;
            if(tb!=null && !tb.Multiline) { int ph=tb.PreferredHeight; if(c.Height<ph) c.Height=ph; return; }
            ComboBox cb = c as ComboBox;
            if(cb!=null) { int ph=cb.PreferredHeight; if(c.Height<ph) c.Height=ph; return; }
            NumericUpDown nud = c as NumericUpDown;
            if(nud!=null) { int ph=nud.PreferredHeight; if(c.Height<ph) c.Height=ph; }
        }
        void NormalizeInputHeights() {
            foreach(Control c in Controls) EnsurePreferredHeight(c);
        }
        void BringInputRowsToFront() {
            // ラベル背景が入力欄を覆って潰れて見えるのを防ぐ（会社名行が典型）。
            foreach(Control c in new Control[]{headerLabel,roleLabel,jobTitleLabel,personLabel,lowerPersonLabel,numberLabel,deptColorLabel}) c.SendToBack();
            foreach(Control c in new Control[]{header,role,person,lowerPerson,number,numberPart1,codeHyphen1,numberPart2,codeHyphen2,numberPart3,department,colorDepartment,deptColor,jobTitle,nameOnly,
                headerFont,roleFont,personFont,lowerPersonFont,numberFont,headerFontUnit,roleFontUnit,personFontUnit,lowerPersonFontUnit,numberFontUnit})
                c.BringToFront();
        }
        void UpdateFormatMemo(LabelSpec spec) {
            string raw = (spec != null && spec.Memo != null) ? spec.Memo.Trim() : "";
            if(raw.Length == 0) {
                formatMemo.Visible = false;
                formatMemo.Text = "";
                formatMemoTip.SetToolTip(formatMemo, "");
                return;
            }
            string full = raw.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
            string display = "注釈：" + full;
            int lineH = TextRenderer.MeasureText("あ", formatMemo.Font).Height;
            int maxH = lineH * 2 + 2;
            Size measured = TextRenderer.MeasureText(display, formatMemo.Font, new Size(formatMemo.Width, 0), TextFormatFlags.WordBreak);
            formatMemo.Top = formats.Bottom + 4;
            formatMemo.Height = Math.Min(maxH, Math.Max(lineH + 2, measured.Height + 2));
            formatMemo.Text = display;
            formatMemo.Visible = true;
            formatMemoTip.SetToolTip(formatMemo, full);
        }
        /// <summary>表示中の入力行を上から積み、PreferredHeight 後も見出しと枠が被らない行間を確保する。</summary>
        void LayoutInputStack(LabelSpec spec) {
            UpdateFormatMemo(spec);
            const int noteHeight = 14;
            int y = formatMemo.Visible ? (formatMemo.Bottom + 8) : HeaderLabelTop;
            bool colorWithDept = colorDepartment.Visible && department.Visible;
            // 上段自由入力＋色区分（OptionalHeading など）：色コンボは役職行
            bool colorWithHeader = colorDepartment.Visible && header.Visible && !department.Visible && !role.Visible && roleLabel.Visible;
            bool colorAsHeader = colorDepartment.Visible && !department.Visible && !header.Visible;
            bool sizeNumber = spec.Layout == "SizeNumber";
            bool colorInRoleRow = colorWithDept || colorWithHeader;

            if(headerLabel.Visible) { headerLabel.Top = y; y += CaptionToField; }
            bool deptColorPlaced = false;
            if(department.Visible) {
                department.Top = y; EnsurePreferredHeight(department);
                y = department.Bottom + AfterFieldGap;
                if(!colorInRoleRow) { y = PlaceDeptColor(y); deptColorPlaced = true; }
            } else if(header.Visible && !sizeNumber) {
                header.Top = y; EnsurePreferredHeight(header);
                y = header.Bottom + AfterFieldGap;
            } else if(colorAsHeader) {
                colorDepartment.Top = y; EnsurePreferredHeight(colorDepartment);
                y = colorDepartment.Bottom + AfterFieldGap;
                y = PlaceDeptColor(y); deptColorPlaced = true;
            } else if(headerLabel.Visible && !sizeNumber) {
                y += FieldHeight + AfterFieldGap;
            }

            if(jobTitle.Visible || jobTitleLabel.Visible) {
                if(jobTitleLabel.Visible) { jobTitleLabel.Top = y; y += CaptionToField; }
                if(jobTitle.Visible) {
                    jobTitle.Top = y; EnsurePreferredHeight(jobTitle);
                    y = jobTitle.Bottom + AfterFieldGap;
                } else y += AfterFieldGap;
            }

            if(sizeNumber) {
                if(roleLabel.Visible) { roleLabel.Top = y; y += CaptionToField; }
                header.Top = y; EnsurePreferredHeight(header);
                y = header.Bottom + AfterFieldGap;
            } else if(roleLabel.Visible || role.Visible || colorInRoleRow) {
                if(roleLabel.Visible) { roleLabel.Top = y; y += CaptionToField; }
                if(role.Visible) {
                    role.Top = y; EnsurePreferredHeight(role);
                    y = role.Bottom + AfterFieldGap;
                } else if(colorInRoleRow) {
                    colorDepartment.Top = y; EnsurePreferredHeight(colorDepartment);
                    y = colorDepartment.Bottom + AfterFieldGap;
                    y = PlaceDeptColor(y); deptColorPlaced = true;
                } else {
                    y += AfterFieldGap;
                }
            }

            if(!deptColorPlaced) y = PlaceDeptColor(y);
            if(personLabel.Visible || person.Visible) {
                if(personLabel.Visible) { personLabel.Top = y; y += CaptionToField; }
                if(person.Visible) {
                    person.Top = y; EnsurePreferredHeight(person);
                    y = person.Bottom + ((lowerPersonLabel.Visible || lowerPerson.Visible) ? AfterFieldGap : AfterPersonToNote);
                }
                if(lowerPersonLabel.Visible || lowerPerson.Visible) {
                    if(lowerPersonLabel.Visible) { lowerPersonLabel.Top = y; y += CaptionToField; }
                    if(lowerPerson.Visible) {
                        lowerPerson.Top = y; EnsurePreferredHeight(lowerPerson);
                        y = lowerPerson.Bottom + AfterPersonToNote;
                    }
                }
                if(personSpaceNote.Visible) {
                    personSpaceNote.Top = y; personSpaceNote.Height = noteHeight;
                    y = personSpaceNote.Bottom + AfterNoteGap;
                } else y += AfterFieldGap - AfterPersonToNote;
            }

            if(numberLabel.Visible || number.Visible || numberPart1.Visible) {
                if(numberLabel.Visible) { numberLabel.Top = y; y += CaptionToField; }
                if(numberPart1.Visible) {
                    numberPart1.Top=y; EnsurePreferredHeight(numberPart1);
                    numberPart2.Top=y; EnsurePreferredHeight(numberPart2);
                    numberPart3.Top=y; EnsurePreferredHeight(numberPart3);
                    int h=numberPart1.Height;
                    codeHyphen1.SetBounds(codeHyphen1.Left,y,codeHyphen1.Width,h);
                    codeHyphen2.SetBounds(codeHyphen2.Left,y,codeHyphen2.Width,h);
                    y = numberPart1.Bottom + AfterFieldGap;
                } else if(number.Visible) {
                    number.Top = y; EnsurePreferredHeight(number);
                    y = number.Bottom + AfterFieldGap;
                }
            }
            if(nameOnly.Visible) { nameOnly.Top = y; y = nameOnly.Bottom + AfterFieldGap; }

            if(digits.Visible) { digits.Top = y; y = digits.Bottom + AfterFieldGap; }
            if(emphasize.Visible) {
                emphasize.Top = y; clearEmphasis.Top = y;
                emphasisGuide.Top = emphasize.Bottom + 4;
            }
            BringInputRowsToFront();
        }
        /// <summary>一覧にない部署のラベル色欄を部署欄の直下に置く（非表示なら何もしない）。</summary>
        int PlaceDeptColor(int y) {
            if(!deptColor.Visible) return y;
            deptColorLabel.Top = y; y += CaptionToField;
            deptColor.Top = y; EnsurePreferredHeight(deptColor);
            return deptColor.Bottom + AfterFieldGap;
        }
        /// <summary>部署が一覧にないとき、期生のとき、手動ラベル色の形式のときラベル色欄を出す。入力の切り替わりでは選択を残さない。</summary>
        void UpdateDeptColorField() {
            if(deptColorUpdating) return;
            deptColorUpdating=true;
            try {
                LabelData d=active>=0?Current():null;
                LabelSpec spec=d!=null?LabelCatalog.Items[active]:null;
                // CohortName（期生）は常に表示。先頭の空欄＝期生の色。期生を変えたらその期生の色に自動で合わせる（記憶しない）。
                bool cohort=spec!=null && spec.Layout=="CohortName";
                // ManualLabelColor の形式。部署は不要で、形式を選んでいるあいだ常に出す。
                bool manual=spec!=null && spec.ManualLabelColor;
                bool show=d!=null && (cohort || manual || LabelCatalog.IsUnlistedDepartment(active,d));
                string mode=!show?"":cohort?"cohort":manual?"manual":"dept";
                if(mode!=deptColorMode) {
                    deptColorMode=mode;
                    deptColor.Items.Clear();
                    if(cohort) deptColor.Items.Add("");
                    if(manual) deptColor.Items.AddRange(LabelCatalog.ManualLabelColors);
                    else if(show || cohort) deptColor.Items.AddRange(LabelCatalog.AllLabelColors());
                    deptColorFor="";
                }
                deptColorLabel.Text=cohort?"ラベル色（期生で自動・変更すると優先）":manual?"ラベル色（タスク追加時に必要）":"ラベル色（一覧にない部署・タスク追加時に必要）";
                int cn; string key=!show?"":cohort?active+"|期生|"+(LabelCatalog.TryCohort(d.Role,out cn)?cn.ToString():""):manual?active+"|手動色":active+"|"+LabelCatalog.SelectedGroup(active,d);
                if(key!=deptColorFor) {
                    deptColor.SelectedIndex=-1; deptColorFor=key;
                    if(cohort) { int i=deptColor.Items.IndexOf(LabelCatalog.ColorName(active,new LabelData{Role=d.Role})); deptColor.SelectedIndex=i>0?i:0; }
                }
                if(deptColor.Visible!=show) {
                    deptColor.Visible=deptColorLabel.Visible=show;
                    LayoutInputStack(LabelCatalog.Items[active]);
                    bool prev=changing; changing=true;
                    try { UpdateFontControls(); } finally { changing=prev; }
                }
            } finally { deptColorUpdating=false; }
        }
        void SetupFontBox(NumericUpDown box, Label unit) {
            box.Minimum=6; box.Maximum=120; box.DecimalPlaces=0; box.Increment=1; box.Value=18;
            Field(box, FontBoxLeft, HeaderFieldTop, FontBoxWidth);
            unit.Text="pt"; unit.TextAlign=ContentAlignment.MiddleLeft;
            Field(unit, FontUnitLeft, HeaderFieldTop, 28); unit.Width=28;
        }
        void PlaceFontBox(NumericUpDown box, Label unit, Control anchor, bool visible) {
            box.Visible=unit.Visible=visible;
            if(!visible || anchor==null) return;
            box.Top=anchor.Top; unit.Top=anchor.Top;
        }
        void SyncFontBox(NumericUpDown box, bool set, float pt, float fallback) {
            decimal value=(decimal)(set?LabelCatalog.PickFont(fallback,true,pt):fallback);
            if(value<box.Minimum) value=box.Minimum;
            if(value>box.Maximum) value=box.Maximum;
            box.Value=value;
        }
        void RefreshUnsetFontDefaults() {
            if(changing || active<0) return;
            LabelSpec spec=LabelCatalog.Items[active];
            LabelData d=Current();
            bool prev=changing; changing=true;
            if(headerFont.Visible && !d.HeaderFontSet) SyncFontBox(headerFont,false,0,LabelCatalog.DefaultHeaderPt(spec,d));
            if(roleFont.Visible && !d.RoleFontSet) SyncFontBox(roleFont,false,0,LabelCatalog.DefaultRolePt(spec));
            if(personFont.Visible && !d.PersonFontSet) SyncFontBox(personFont,false,0,LabelCatalog.DefaultPersonPt(spec,d));
            if(lowerPersonFont.Visible && !d.LowerNameFontSet) SyncFontBox(lowerPersonFont,false,0,LabelCatalog.DefaultLowerNamePt(spec,d));
            if(numberFont.Visible && !d.NumberFontSet) SyncFontBox(numberFont,false,0,LabelCatalog.DefaultNumberPt(spec,d));
            changing=prev;
        }
        void UpdateFontControls() {
            LabelSpec spec=LabelCatalog.Items[active];
            LabelData d=drafts[active];
            // 色区分だけの見出し（入力テキストを印字しない）にはptを出さない。
            bool colorOnlyHeader=colorDepartment.Visible && !header.Visible && !department.Visible && headerLabel.Visible;
            bool colorOnlyRole=colorDepartment.Visible && !role.Visible && roleLabel.Visible && LabelCatalog.DepartmentNames(active)!=null;
            bool showHeader=spec.UsesHeaderFont && (header.Visible || department.Visible) && !colorOnlyHeader;
            bool showRole=spec.UsesRoleFont && role.Visible && !colorOnlyRole;
            bool showPerson=spec.UsesPersonFont && person.Visible;
            bool showLower=spec.SeparateNameLines && lowerPerson.Visible;
            bool showNumber=spec.UsesNumberFont && (number.Visible || numberPart1.Visible);
            Control headerAnchor=department.Visible?(Control)department:(Control)header;
            Control numberAnchor=numberPart1.Visible?(Control)numberPart3:(Control)number;
            PlaceFontBox(headerFont, headerFontUnit, headerAnchor, showHeader);
            PlaceFontBox(roleFont, roleFontUnit, role, showRole);
            PlaceFontBox(personFont, personFontUnit, person, showPerson);
            PlaceFontBox(lowerPersonFont, lowerPersonFontUnit, lowerPerson, showLower);
            PlaceFontBox(numberFont, numberFontUnit, numberAnchor, showNumber);
            SyncFontBox(headerFont, d.HeaderFontSet, d.HeaderFontPt, LabelCatalog.DefaultHeaderPt(spec,d));
            SyncFontBox(roleFont, d.RoleFontSet, d.RoleFontPt, LabelCatalog.DefaultRolePt(spec));
            SyncFontBox(personFont, d.PersonFontSet, d.PersonFontPt, LabelCatalog.DefaultPersonPt(spec,d));
            SyncFontBox(lowerPersonFont, d.LowerNameFontSet, d.LowerNameFontPt, LabelCatalog.DefaultLowerNamePt(spec,d));
            SyncFontBox(numberFont, d.NumberFontSet, d.NumberFontPt, LabelCatalog.DefaultNumberPt(spec,d));
        }
        LabelData Current() {
            LabelData d=new LabelData {
                Header=(LabelCatalog.DepartmentNames(active)!=null?department.Text:header.Text).Replace('　',' '),
                Role=role.Text.Replace('　',' '), Person=person.Text.Replace('　',' '), Number=number.Text.Replace('　',' '),
                Title=jobTitle.Visible?(jobTitle.Text??"").Replace('　',' '):(drafts[active].Title??""),
                CustomColor=deptColor.Visible && deptColor.SelectedIndex>=0?deptColor.Text:"",
                Digits=digits.SelectedIndex==1?5:4,
                ColorDepartment=LabelCatalog.ColorGroups(active).Length>0?colorDepartment.Text:drafts[active].ColorDepartment,
                EmphasisStart=emphasisStart, EmphasisLength=emphasisLength,
                NameOnly=nameOnly.Visible && nameOnly.Checked,
                HeaderFontSet=drafts[active].HeaderFontSet, HeaderFontPt=drafts[active].HeaderFontPt,
                RoleFontSet=drafts[active].RoleFontSet, RoleFontPt=drafts[active].RoleFontPt,
                PersonFontSet=drafts[active].PersonFontSet, PersonFontPt=drafts[active].PersonFontPt,
                LowerNameFontSet=drafts[active].LowerNameFontSet, LowerNameFontPt=drafts[active].LowerNameFontPt,
                NumberFontSet=drafts[active].NumberFontSet, NumberFontPt=drafts[active].NumberFontPt
            };
            if(active>=0 && LabelCatalog.Items[active].SeparateNameLines) {
                d.HasLowerName=true;
                d.LowerName=lowerPerson.Text.Replace('　',' ').Trim();
                d.Person=LabelCatalog.JoinNamePartLines(person.Text, lowerPerson.Text);
            }
            if(headerFont.Visible && d.HeaderFontSet) d.HeaderFontPt=(float)headerFont.Value;
            if(roleFont.Visible && d.RoleFontSet) d.RoleFontPt=(float)roleFont.Value;
            if(personFont.Visible && d.PersonFontSet) d.PersonFontPt=(float)personFont.Value;
            if(lowerPersonFont.Visible && d.LowerNameFontSet) d.LowerNameFontPt=(float)lowerPersonFont.Value;
            if(numberFont.Visible && d.NumberFontSet) d.NumberFontPt=(float)numberFont.Value;
            return d;
        }
        void SetEmphasis() {
            if(person.SelectionLength==0 || String.IsNullOrWhiteSpace(person.SelectedText)) {
                emphasisGuide.Text="名前の中で、大きくする文字を\r\nドラッグして選択してください。"; return;
            }
            emphasisStart=person.SelectionStart; emphasisLength=person.SelectionLength;
            UpdateEmphasisGuide(); UpdatePreview();
        }
        void UpdateEmphasisGuide() {
            LabelData d=Current();
            emphasisGuide.Text=LabelCatalog.HasEmphasis(d)?"大きく印字："+d.Person.Substring(d.EmphasisStart,d.EmphasisLength)+"\r\n名前を編集した場合は、指定し直してください。":"名前の中で大きくする文字を選択し、\r\n「選択部分を大きく」を押してください。";
        }
        void SwitchKind()
        {
            if(active>=0) {
                if(IsPairKind(active)) SavePairGrid(active);
                drafts[active]=Current();
                foreach(int id in LabelCatalog.ForCustomer(LabelCatalog.Items[active].Customer)) {
                    drafts[id].Person=drafts[active].Person; drafts[id].Number=drafts[active].Number; drafts[id].Digits=drafts[active].Digits;
                    drafts[id].PersonFontSet=drafts[active].PersonFontSet; drafts[id].PersonFontPt=drafts[active].PersonFontPt;
                    drafts[id].NumberFontSet=drafts[active].NumberFontSet; drafts[id].NumberFontPt=drafts[active].NumberFontPt;
                    if(LabelCatalog.Items[id].SeparateNameLines && LabelCatalog.Items[active].SeparateNameLines) {
                        drafts[id].HasLowerName=drafts[active].HasLowerName;
                        drafts[id].LowerName=drafts[active].LowerName;
                        drafts[id].LowerNameFontSet=drafts[active].LowerNameFontSet;
                        drafts[id].LowerNameFontPt=drafts[active].LowerNameFontPt;
                    } else if(LabelCatalog.Items[id].SeparateNameLines) {
                        drafts[id].HasLowerName=false;
                        drafts[id].LowerName="";
                    }
                    if(String.Join("|",LabelCatalog.ColorGroups(active))==String.Join("|",LabelCatalog.ColorGroups(id))) drafts[id].ColorDepartment=drafts[active].ColorDepartment;
                    drafts[id].EmphasisStart=drafts[active].EmphasisStart; drafts[id].EmphasisLength=drafts[active].EmphasisLength;
                    if(LabelCatalog.DepartmentNames(active)!=null && LabelCatalog.DepartmentNames(id)!=null) { drafts[id].Header=drafts[active].Header; drafts[id].Role=drafts[active].Role; drafts[id].Title=drafts[active].Title; }
                    if(LabelCatalog.Items[active].Layout==LabelCatalog.Items[id].Layout) {
                        drafts[id].Role=drafts[active].Role; drafts[id].Title=drafts[active].Title;
                        drafts[id].HeaderFontSet=drafts[active].HeaderFontSet; drafts[id].HeaderFontPt=drafts[active].HeaderFontPt;
                        drafts[id].RoleFontSet=drafts[active].RoleFontSet; drafts[id].RoleFontPt=drafts[active].RoleFontPt;
                        if(LabelCatalog.Items[active].Layout=="DeptNumberName" || LabelCatalog.Items[active].Layout=="OptionalHeading" || LabelCatalog.Items[active].Layout=="StarRoman") drafts[id].Header=drafts[active].Header;
                    }
                }
            }
            active=kinds.SelectedIndex; changing=true;
            LabelSpec spec=LabelCatalog.Items[active];
            selecting=true;
            SelectedCustomerIndex=spec.Customer;
            formats.Items.Clear();
            int[] options=LabelCatalog.ForCustomer(spec.Customer);
            int matched=0;
            for(int n=0;n<options.Length;n++) { formats.Items.Add(LabelCatalog.Items[options[n]].Format); if(options[n]==active) matched=n; }
            // Clear/Add 後は必ず通常寄りの matched を選ぶ（未設定のまま外国人側に残るのを防ぐ）
            if(options.Length>0) { formats.SelectedIndex=matched; lastFormats[spec.Customer]=matched; }
            formats.Enabled=options.Length>1;
            selecting=false;
            LabelData d=drafts[active]; department.Visible=active==3; header.Visible=active!=3; department.SelectedItem=d.Header; header.Text=d.Header; role.Text=d.Role; person.Text=d.Person;
            // 桁数を先に広げてから代入する（3欄番号「1-23-45」が前形式の MaxLength で切れないように）。
            number.MaxLength=NumberInputMaxLength(spec, d.Digits==5?5:4);
            number.Text=d.Number;
            person.MaxLength=PersonInputMaxLength(spec);
            emphasisStart=d.EmphasisStart; emphasisLength=d.EmphasisLength;
            emphasize.Visible=clearEmphasis.Visible=emphasisGuide.Visible=spec.Layout=="MixedName";
            UpdateEmphasisGuide();
            header.ReadOnly=active<2; header.MaxLength=active==2?4:12; headerLabel.Text=active==2?"従業員No":active==3?"部署":"会社名";
            role.Visible=roleLabel.Visible=active==3; role.MaxLength=10; digits.Visible=active<2; digits.SelectedIndex=d.Digits==5?1:0;
            if(active>=4) { header.Visible=headerLabel.Visible=spec.Layout=="HeadingName"; header.ReadOnly=true; header.Text=spec.Heading; headerLabel.Text="会社名（定型）"; }
            else headerLabel.Visible=true;
            string[] departments=LabelCatalog.DepartmentNames(active);
            department.Items.Clear(); department.Visible=departments!=null;
            if(departments!=null) { department.Items.AddRange(departments); department.SelectedItem=d.Header; if(department.SelectedIndex<0) department.Text=d.Header??""; header.Visible=false; headerLabel.Visible=true; headerLabel.Text="部署"; }
            role.Visible=roleLabel.Visible=active==3 || spec.Layout=="QR";
            roleLabel.Text="役職"; role.MaxLength=20;
            if(spec.Layout=="DeptRoleName") {role.Visible=roleLabel.Visible=true;roleLabel.Text="役職（ない場合は空欄）";}
            if(spec.Layout=="RoleName") { role.Visible=roleLabel.Visible=true; roleLabel.Text="役職（空欄なら氏名のみ）"; }
            if(spec.Layout=="InitialName" || spec.Layout=="InitialMixed") { role.Visible=roleLabel.Visible=true; roleLabel.Text="名前の1文字目（同姓の方のみ）"; role.MaxLength=1; }
            if(spec.Layout=="CohortName") { role.Visible=roleLabel.Visible=true; roleLabel.Text="期生（例：5）"; role.MaxLength=3; }
            if(spec.Layout=="DeptFurigana") {role.Visible=roleLabel.Visible=true;roleLabel.Text="苗字のふりがな（ひらがな）";role.MaxLength=40; if(departments==null){header.Visible=headerLabel.Visible=true;header.ReadOnly=false;header.MaxLength=40;header.Text=d.Header;headerLabel.Text="部署名";}}
            if(spec.Layout=="RoleName" && spec.Reading=="ローマ字") { role.Visible=roleLabel.Visible=true; roleLabel.Text="カタカナ氏名"; role.MaxLength=40; }
            // 任意役職コンボ（ふりがな Role と独立）。空要素＝未選択。
            jobTitle.Items.Clear(); jobTitle.Visible=jobTitleLabel.Visible=false;
            if(spec.Titles!=null && spec.Titles.Length>0) {
                jobTitle.Items.AddRange(spec.Titles);
                jobTitle.Visible=jobTitleLabel.Visible=true;
                jobTitleLabel.Text="役職（任意・入力時のみ部署横に表示）";
                string want=(d.Title??"").Trim();
                int ti=0; for(int i=0;i<spec.Titles.Length;i++) if(spec.Titles[i]==want) { ti=i; break; }
                jobTitle.SelectedIndex=ti;
            }
            if(spec.Layout=="StarRoman") {header.Visible=headerLabel.Visible=true;header.ReadOnly=false;header.MaxLength=100;header.Text=d.Header;headerLabel.Text="苗字（ローマ字）";role.Visible=roleLabel.Visible=true;roleLabel.Text="☆の数（なし＝0）";role.MaxLength=2;if(role.Text=="")role.Text="0";}
            if(spec.Layout=="DeptOnly" || spec.Layout=="OptionalHeading") {header.Visible=headerLabel.Visible=true;header.ReadOnly=false;header.MaxLength=40;header.Text=d.Header;headerLabel.Text=spec.Layout=="DeptOnly"?"部署名（印字する内容）":"部署名（空欄なら氏名のみ）";}
            if(spec.Layout=="DeptNumberName") { header.Visible=headerLabel.Visible=true; header.ReadOnly=false; header.MaxLength=30; header.Text=d.Header; headerLabel.Text="部署（印字する内容）"; }
            // 部署で色が決まる区分（見出し「部署」）は直接入力可。それ以外（性別・区分など）は従来どおり一覧から選ぶだけ。
            bool freeColorDept=LabelCatalog.DepartmentColorFreeInput(active) && !spec.ColorFromDepartment;
            colorDepartment.Items.Clear();
            colorDepartment.DropDownStyle=freeColorDept?ComboBoxStyle.DropDown:ComboBoxStyle.DropDownList;
            colorDepartment.AutoCompleteMode=freeColorDept?AutoCompleteMode.SuggestAppend:AutoCompleteMode.None;
            colorDepartment.AutoCompleteSource=freeColorDept?AutoCompleteSource.ListItems:AutoCompleteSource.None;
            colorDepartment.MaxLength=freeColorDept?40:0;
            string[] groups=LabelCatalog.ColorGroups(active);
            colorDepartment.Items.AddRange(groups);
            colorDepartment.Visible=groups.Length>0 && spec.Layout!="CohortName" && !spec.ColorFromDepartment; colorDepartment.SelectedItem=d.ColorDepartment;
            if(freeColorDept && colorDepartment.SelectedIndex<0) colorDepartment.Text=d.ColorDepartment??"";
            // 形式を切り替えたら、一覧にない部署のラベル色は選び直し（記憶しない）
            deptColorUpdating=true; deptColor.SelectedIndex=-1; deptColor.Visible=deptColorLabel.Visible=false; deptColorFor=""; deptColorMode=""; deptColorUpdating=false;
            if(groups.Length>0 && spec.Layout!="CohortName" && !spec.ColorFromDepartment) {
                string caption=spec.ColorCaption+"（ラベル色）";
                // OptionalHeading は上段自由入力を残し、色選択だけ役職行へ出す。
                if(departments!=null || spec.Layout=="OptionalHeading") { role.Visible=false; roleLabel.Visible=true; roleLabel.Text=caption; }
                else { header.Visible=false; headerLabel.Visible=true; headerLabel.Text=caption; }
            }
            if(spec.Layout=="SizeNumber") { role.Visible=false; roleLabel.Visible=true; roleLabel.Text="その他サイズ（例：10L）"; header.Visible=true; header.ReadOnly=false; header.MaxLength=5; header.Text=d.Header; }
            person.Visible=personLabel.Visible=personSpaceNote.Visible=spec.NeedsName;
            personLabel.Text=(spec.SurnameOnly || spec.Layout=="Surname"?"苗字":"名前")+(spec.Reading!=""?"（"+spec.Reading+"で入力）":spec.SurnameOnly || spec.Layout=="Surname"?"（苗字のみ印字）":"（フルネーム）");
            if(spec.InputCaption!="")personLabel.Text=spec.InputCaption;
            bool separateLines=spec.SeparateNameLines;
            lowerPerson.Visible=lowerPersonLabel.Visible=separateLines;
            if(separateLines) {
                personLabel.Text="上段";
                lowerPersonLabel.Text="下段";
                lowerPerson.MaxLength=person.MaxLength;
                SyncNamePartFieldsFromData(d);
            } else {
                lowerPerson.Text="";
            }
            number.Visible=numberLabel.Visible=spec.NeedsNumber;
            nameOnly.Visible=spec.NameOnlyOption; nameOnly.Checked=spec.NameOnlyOption && d.NameOnly;
            numberLabel.Text=active<4 || spec.Layout=="QR"?"社員番号（コードに変換する内容）":"管理番号（印字する番号）";
            if(spec.NumberLength>0) numberLabel.Text=(spec.Layout=="NumberName" || spec.Layout=="CohortName"?"社員番号":"番号")+"（数字"+spec.NumberLength+"桁"+(spec.OptionalNumber?"・未入力可":"")+"）";
            if(spec.Layout=="PrefixName") numberLabel.Text="丸数字の番号（1～50）";
            bool companyCode=spec.Layout=="CompanyCodeName";
            numberPart1.Visible=numberPart2.Visible=numberPart3.Visible=companyCode;
            codeHyphen1.Visible=codeHyphen2.Visible=companyCode;
            if(companyCode) {
                number.Visible=false;
                numberLabel.Visible=true;
                numberLabel.Text="番号（第1欄 - 第2欄 - 第3欄）";
            }

            LayoutInputStack(spec);
            UpdateNumberGuide();
            UpdateFontControls();
            if(companyCode) SyncCompanyCodePartsFromNumber();
            ApplyAutoPrinter(spec);
            document.DefaultPageSettings.Landscape=LandscapeForKind(active);
            ApplyPairChrome(spec);
            changing=false; Safe(UpdateSample); Safe(LoadPapers); UpdatePreview();
        }
        /// <summary>氏名欄の最大文字数。</summary>
        internal static int PersonInputMaxLength(LabelSpec spec) {
            if(BigNameLabel.IsBig(spec)) return BigNameLabel.PersonMaxLength;
            if(spec.PersonMaxLengthOverride>0) return spec.PersonMaxLengthOverride;
            return spec.ManualLabelColor || spec.Reading=="ローマ字" || spec.Reading=="半角カタカナ"?100:spec.Layout=="FreeText"?40:20;
        }
        /// <summary>注記の帯（貼り付け先の下の行）を出す形式か。</summary>
        internal static bool ShowsNoteBand(LabelSpec spec) {
            if(spec.ShowNoteBandOverride.HasValue) return spec.ShowNoteBandOverride.Value;
            return true;
        }
        int NumberInputMaxLength(LabelSpec spec, int yotsubaDigitCount) {
            if(active<2) return yotsubaDigitCount+1;
            if(spec.NumberMaxLengthOverride>0) return spec.NumberMaxLengthOverride;
            if(active<4) return LabelRenderer.NumberLimits[active];
            if(spec.Layout=="QR") return 6;
            if(spec.Layout=="CompanyCodeName") return LabelCatalog.CompanyCodeNumberMaxLength;
            if(spec.NumberLength>0) return spec.NumberLength;
            return 10;
        }
        void DigitOnlyKeyPress(object sender, KeyPressEventArgs e) {
            if(char.IsControl(e.KeyChar)) return;
            if(e.KeyChar<'0' || e.KeyChar>'9') e.Handled=true;
        }
        void OnCompanyCodePartChanged(object sender, EventArgs e) {
            if(changing) return;
            TextBox box=sender as TextBox;
            if(box!=null) {
                string cleaned=LabelCatalog.HalfWidthDigits(box.Text??"");
                if(cleaned!=box.Text) {
                    int caret=box.SelectionStart;
                    changing=true;
                    box.Text=cleaned;
                    box.SelectionStart=Math.Max(0, Math.Min(caret, cleaned.Length));
                    changing=false;
                }
            }
            if(active<0 || LabelCatalog.Items[active].Layout!="CompanyCodeName") return;
            changing=true;
            number.Text=LabelCatalog.JoinCompanyCodeNumber(numberPart1.Text, numberPart2.Text, numberPart3.Text);
            changing=false;
            RefreshUnsetFontDefaults();
            UpdatePreview();
        }
        /// <summary>number の文字列を3欄へ反映する。旧5桁は 1-23-45 に直してから表示する。</summary>
        void SyncCompanyCodePartsFromNumber() {
            string raw=(number.Text??"").Replace('　',' ').Trim();
            string a,b,c;
            bool ok=LabelCatalog.TrySplitCompanyCodeNumber(raw, out a, out b, out c);
            if(!ok) {
                a=LabelCatalog.HalfWidthDigits(raw);
                if(a.Length>LabelCatalog.CompanyCodePartMaxLength) a=a.Substring(0, LabelCatalog.CompanyCodePartMaxLength);
                b=""; c="";
            }
            bool prev=changing;
            changing=true;
            try {
                if(numberPart1.Text!=a) numberPart1.Text=a;
                if(numberPart2.Text!=b) numberPart2.Text=b;
                if(numberPart3.Text!=c) numberPart3.Text=c;
                if(ok) {
                    string canon=a+"-"+b+"-"+c;
                    if((number.Text??"")!=canon) number.Text=canon;
                }
            } finally { changing=prev; }
        }
        void SyncNamePartFieldsFromData(LabelData d) {
            string upper, lower;
            LabelCatalog.GetNamePartLines(LabelCatalog.Items[active], d, out upper, out lower);
            bool prev=changing;
            changing=true;
            try {
                if(person.Text!=upper) person.Text=upper;
                if(lowerPerson.Text!=lower) lowerPerson.Text=lower;
            } finally { changing=prev; }
        }
        void UpdateNumberGuide()
        {
            LabelSpec spec=LabelCatalog.Items[active];
            UpdateColorLegend();
            Color bandBlue=Color.FromArgb(218,237,255);
            int count=digits.SelectedIndex==1?5:4;
            number.MaxLength=NumberInputMaxLength(spec, count);
            if(active<2 && number.Text.Length>number.MaxLength) number.Text=number.Text.Substring(0,number.MaxLength);
            guide.Text="使用するラベル：白　｜　サイズ："+(active==0?"小（幅50mm・カット長24mm）":"大（幅50mm・カット長80mm）")+(active<2?"\r\nQRコード：Y＋数字"+count+"桁（例："+(count==5?"Y12345":"Y1234")+"／合計"+(count+1)+"文字）":"");
            // 青帯: 形式を選んだら常に詳細な貼り付け先を出す
            smallPlacement.Visible=true;
            smallPlacement.Text=BigNameLabel.IsBig(spec) && string.IsNullOrEmpty(spec.Placement)?"大名前ラベル（BarTender 200 × 100mm）":DeptNamePairLabel.IsDeptNamePair(spec) && string.IsNullOrEmpty(spec.Placement)?"部署・氏名2段（左右 50 × 24mm）":"貼り付け先："+spec.Placement;
            smallPlacement.Font=placementBold;
            smallPlacement.BackColor=bandBlue;
            // 注記／要確認のみ表示（緑帯 GarmentSummary は別途維持）。
            largePlacement.Text=spec.Pending!=""?"要確認："+spec.Pending:spec.Note+(spec.ColorGuide!=""?(spec.Note!=""?" ／ ":"")+"色の指定："+spec.ColorGuide:"");
            largePlacement.Visible=largePlacement.Text!="" && ShowsNoteBand(spec);
            largePlacement.Font=Font;
            largePlacement.BackColor=BackColor;
            if(active>=4) {
                if(BigNameLabel.IsBig(spec)) {
                    guide.Text="サイズ：200 × 100mm（用紙 100 × 200mm・縦）　｜　プリンター："+BigNameLabel.PrinterName;
                } else if(DeptNamePairLabel.IsDeptNamePair(spec)) {
                    guide.Text="サイズ：100 × 24mm（左右 50 × 24mm）　｜　プリンター："+BigNameLabel.PrinterName;
                } else {
                    string color=LabelCatalog.ColorName(active,Current());
                    guide.Text=(color!=""?"使用するラベル："+color+"　｜　":"")+"サイズ："+(spec.UnknownSize?"未指定":spec.Small?"小（幅50mm・カット長24mm）":"大（幅50mm・カット長80mm）")+"\r\n"+(spec.Family=="MS PGothic"?"Pゴシック":spec.Family=="MS PMincho"?(spec.HeaderFamily!=""?"上段："+spec.HeaderFamily+"／下段P明朝":"P明朝"):"HG丸ゴシック")+(spec.StrictFont?"／氏名は20pt固定（収まらない場合は印刷できません）":"／文字の大きさは印字範囲に合わせて自動調整")+"／各欄右のptで変更可";
                }
            }
            UpdateGarmentSummary();
            ResizePlacementGuides();
            // 高さ確定後に同Y・重なりを矯正（Resize より前だと青帯が緑帯に隠れることがある）
            EnsurePlacementBandStack();
            UpdateClientColorField();
            UpdateDeptColorField();
        }
        /// <summary>先方から指定のときだけ、プリンター見出しの直上にタスク用色入力を出す。</summary>
        void UpdateClientColorField()
        {
            bool show=active>=0 && BatchValidation.NeedsClientColorInput(active,Current());
            const int gap=8;
            int needed=show?gap+FieldHeight:0;
            int delta=needed-clientColorSlot;
            if(delta!=0) {
                // プリンター見出し行（＝printers の CaptionToField 上）以降を押し下げ／戻す
                int printerCaptionTop=printers.Top-CaptionToField;
                foreach(Control control in footerControls) {
                    if(control.Top>=printerCaptionTop) control.Top+=delta;
                }
                ClientSize=new Size(ClientSize.Width,ClientSize.Height+delta);
                clientColorSlot=needed;
            }
            clientColorLabel.Visible=clientColor.Visible=show;
            if(show) {
                string[] choices=LabelCatalog.Items[active].ClientColorChoices;
                bool limited=choices!=null && choices.Length>0;
                string keep=clientColor.Text??"";
                clientColor.BeginUpdate();
                try {
                    clientColor.Items.Clear();
                    if(limited) {
                        clientColor.DropDownStyle=ComboBoxStyle.DropDownList;
                        clientColor.Items.AddRange(choices);
                        int idx=Array.IndexOf(choices,keep);
                        clientColor.SelectedIndex=idx;
                    } else {
                        clientColor.DropDownStyle=ComboBoxStyle.DropDown;
                        clientColor.Text=keep;
                    }
                } finally { clientColor.EndUpdate(); }
                int printerCaptionTop=printers.Top-CaptionToField;
                int y=printerCaptionTop-FieldHeight;
                clientColorLabel.SetBounds(LeftX,y+4,160,18);
                clientColor.SetBounds(LeftX+170,y,200,FieldHeight);
                clientColorLabel.BringToFront();
                clientColor.BringToFront();
            } else {
                // 非表示時は値を残さずクリア（別形式へ切替後の誤適用防止）
                clientColor.DropDownStyle=ComboBoxStyle.DropDown;
                clientColor.Items.Clear();
                clientColor.Text="";
            }
        }
        /// <summary>複数形式の顧客だけ、貼り付け先帯の上に商品→大/小対応の色違い帯を出す。</summary>
        void UpdateGarmentSummary() {
            string text=active<0?"":LabelCatalog.GarmentSummary(LabelCatalog.Items[active].Customer);
            bool show=text!="";
            garmentSummary.Text=show?text:"";
            garmentSummary.Font=Font;
            garmentSummary.BackColor=Color.FromArgb(232,245,220);
            garmentSummary.Visible=show;
            int measured=show?TextRenderer.MeasureText(text,garmentSummary.Font,new Size(Math.Max(40,garmentSummary.Width-10),1000),TextFormatFlags.WordBreak).Height:0;
            int unwrapped=show?Math.Max(TextRenderer.MeasureText(text,garmentSummary.Font).Width,text.Length*garmentSummary.Font.Height):0;
            int conservative=show?(int)Math.Ceiling(unwrapped/(double)Math.Max(40,garmentSummary.Width-10))*garmentSummary.Font.Height:0;
            int needed=show?Math.Max(23,Math.Max(measured,conservative)+4):0;
            int delta=needed-garmentSummarySlot;
            if(delta!=0) {
                foreach(Control control in footerControls)
                    if(control!=garmentSummary && control.Top>=garmentSummary.Top) control.Top+=delta;
                ClientSize=new Size(ClientSize.Width,ClientSize.Height+delta);
                garmentSummarySlot=needed;
            }
            garmentSummary.Height=needed;
        }
        /// <summary>緑帯と青帯が同Y・高さ0で消えたように見えないよう、積み順を矯正する。</summary>
        void EnsurePlacementBandStack() {
            int minSmall=garmentSummary.Top+garmentSummary.Height;
            if(smallPlacement.Top<minSmall) {
                int delta=minSmall-smallPlacement.Top;
                foreach(Control control in footerControls)
                    if(control!=garmentSummary && control.Top>=smallPlacement.Top) control.Top+=delta;
                ClientSize=new Size(ClientSize.Width,ClientSize.Height+delta);
            }
            if(largePlacement.Visible && largePlacement.Top<smallPlacement.Bottom) {
                int delta=smallPlacement.Bottom-largePlacement.Top;
                foreach(Control control in footerControls)
                    if(control!=smallPlacement && control!=garmentSummary && control.Top>=largePlacement.Top) control.Top+=delta;
                ClientSize=new Size(ClientSize.Width,ClientSize.Height+delta);
            }
        }
        void ResizePlacementGuides() {
            foreach(Label label in new Label[]{smallPlacement,largePlacement}) {
                int measured=label.Visible?TextRenderer.MeasureText(label.Text,label.Font,new Size(Math.Max(40,label.Width-10),1000),TextFormatFlags.WordBreak).Height:0;
                int unwrapped=label.Visible?Math.Max(TextRenderer.MeasureText(label.Text,label.Font).Width,label.Text.Length*label.Font.Height):0;
                int conservative=label.Visible?(int)Math.Ceiling(unwrapped/(double)Math.Max(40,label.Width-10))*label.Font.Height:0;
                // 非表示帯は高さ0にして隙間・重なりの誤表示を防ぐ
                int needed=label.Visible?Math.Max(23,Math.Max(measured,conservative)+4):0;
                int delta=needed-label.Height;
                if(delta==0) continue;
                foreach(Control control in footerControls) if(control.Top>label.Top) control.Top+=delta;
                label.Height=needed; ClientSize=new Size(ClientSize.Width,ClientSize.Height+delta);
            }
        }
        void UpdateColorLegend()
        {
            string[] groups=LabelCatalog.ColorGroups(active), groupColors=LabelCatalog.GroupColors(active);
            System.Collections.Generic.List<string> colors=new System.Collections.Generic.List<string>();
            foreach(string color in groupColors) if(!colors.Contains(color)) colors.Add(color);
            int cardWidth=Math.Max(180,(ClientSize.Width-LeftX*2-10)/2);
            int gap=Math.Max(8,ClientSize.Width-LeftX*2-cardWidth*2);
            int cardHeight=34;
            foreach(string color in colors) {
                string list="";
                for(int i=0;i<groups.Length;i++) if(groupColors[i]==color) list+="【"+groups[i]+"】 ／ ";
                cardHeight=Math.Max(cardHeight,TextRenderer.MeasureText(list,Font,new Size(Math.Max(120,cardWidth-12),1000),TextFormatFlags.WordBreak).Height+20);
            }
            // 見本・注意書きの下に確保。footer（プリンター以降）だけ押し下げ、入力／見本とは重ねない。
            int targetHeight=colors.Count==0?0:((colors.Count+1)/2)*(cardHeight+4)+4;
            if(targetHeight!=legendHeight) {
                int delta=targetHeight-legendHeight;
                foreach(Control control in footerControls) control.Top+=delta;
                ClientSize=new Size(ClientSize.Width,ClientSize.Height+delta); legendHeight=targetHeight;
            }
            for(int n=0;n<colorLegend.Length;n++) {
                colorLegend[n].Visible=n<colors.Count;
                if(n>=colors.Count) continue;
                colorLegend[n].SetBounds(LeftX+(n%2)*(cardWidth+gap),LegendTop+(n/2)*(cardHeight+4),cardWidth,cardHeight);
                colorLegend[n].BackColor=LabelCatalog.Swatch(colors[n]);
                string list="";
                for(int d=0;d<groups.Length;d++) if(groupColors[d]==colors[n]) {
                    if(list!="") list+=" ／ ";
                    string name=groups[d];
                    list+=name==LabelCatalog.SelectedGroup(active,Current()) && LabelCatalog.ColorName(active,Current())==colors[n]?"【"+name+"】":name;
                }
                colorLegend[n].Text=colors[n]+"ラベル"+(LabelCatalog.ColorName(active,Current())==colors[n]?"（【 】は選択中の区分）":"")+"\r\n"+list;
                colorLegend[n].BringToFront();
            }
        }
        void UpdateSample()
        {
            string colorName=LabelCatalog.ColorName(active,Current());
            sampleColor.Visible=colorName!=""; sampleColor.Text="ラベル色："+colorName; sampleColor.BackColor=BackColor;
            string legacyHeader = !string.IsNullOrEmpty(LabelCatalog.Items[active].Heading) ? LabelCatalog.Items[active].Heading : "サンプル株式会社";
            LabelData example=new LabelData { Digits=digits.SelectedIndex==1?5:4, Header=active<2?legacyHeader:active==2?"1234":"製造課",Role=active==3?"主任":"",Person="山田 太郎",Number=active<2?(digits.SelectedIndex==1?"Y12345":"Y1234"):active==2?"12345678":"123456" };
            if(active>=4) { example.Header=LabelCatalog.Items[active].Heading; example.Number="101"; if(active==4) example.Person="山田"; }
            string[] departments=LabelCatalog.DepartmentNames(active);
            if(departments!=null) example.Header=department.SelectedIndex>=0?department.Text:departments[0];
            if(LabelCatalog.Items[active].Layout=="QR") { example.Number="123456"; example.Role="主任"; }
            if(LabelCatalog.Items[active].Layout=="MixedName") { example.Person="ブイ ティ ツオン アン"; example.EmphasisStart=example.Person.LastIndexOf("アン"); example.EmphasisLength=2; }
            LabelSpec spec=LabelCatalog.Items[active];
            if(spec.Reading=="カタカナ") example.Person="ヤマダ タロウ";
            if(spec.Reading=="ひらがな") example.Person="やまだ たろう";
            if(spec.Reading=="半角カタカナ")example.Person="ﾔﾏﾀﾞ ﾀﾛｳ";
            if(spec.Reading=="ローマ字")example.Person="Yamada Taro";
            if(spec.Layout=="DeptOnly")example.Header="鮮魚";
            if(spec.Layout=="DeptFurigana"){example.Role="やまだ";example.Person="山田";example.Title="";}
            if(spec.Layout=="StarRoman"){example.Header="YAMADA";example.Role="3";example.Person="山田";}
            if(spec.Layout=="OptionalHeading")example.Header="製造";
            if(spec.Layout=="SplitCode")example.Person="M-23";
            if(spec.Layout=="FreeText")example.Person=spec.InputCaption.Contains("ファースト")?"タロウ":"M";
            if(spec.NumberLength>0) example.Number="1234567890".Substring(0,spec.NumberLength);
            if(spec.Layout=="CompanyCodeName") example.Number="1-23-45";
            if(spec.Layout=="PrefixName") example.Number="13";
            if(spec.Layout=="DeptNumberName") example.Header="製造";
            if(spec.Layout=="RoleName" || spec.Layout=="DeptRoleName") example.Role=(spec.Reading=="ローマ字"?"ヤマダ":"主任");
            if(spec.Layout=="InitialName" || spec.Layout=="InitialMixed") example.Role="太";
            if(spec.Layout=="CohortName") example.Role=role.Text==""?"1":role.Text;
            if(spec.Layout=="SizeNumber") { example.ColorDepartment=colorDepartment.Text==""?"M":colorDepartment.Text; example.Header=header.Text==""?"10L":header.Text; example.Number="60"; }
            // 形式ごとの完成見本だけ差し替える（他形式の山田 太郎等はそのまま）
            if(!string.IsNullOrEmpty(spec.SamplePerson)) example.Person=spec.SamplePerson;
            if(BigNameLabel.IsBig(spec)) example.Person="山田";
            Size size=LabelCatalog.Millimetres(active);
            Bitmap bitmap=new Bitmap(size.Width*6,size.Height*6);
            try { using(Graphics g=Graphics.FromImage(bitmap)) { g.Clear(LabelCatalog.Swatch(colorName)); g.ScaleTransform(6*0.254f,6*0.254f); LabelRenderer.Draw(g,active,example); } }
            catch { bitmap.Dispose(); throw; }
            sample.BackColor=LabelCatalog.Swatch(colorName);
            // 見本枠は色帯（LegendTop）より上に固定し、押し下げで食い込ませない
            sample.SetBounds(PreviewX,SampleTop,LabelCatalog.Items[active].Small||BigNameLabel.IsBig(LabelCatalog.Items[active])?160:150,SampleHeight);
            Image old=sample.Image; sample.Image=bitmap; if(old!=null) old.Dispose();
        }
        void UpdatePreview() {
            Safe(delegate { if(IsActivePair()) SyncPairScreen(); PrintOffset offset=CurrentOffset();Bitmap bmp=CreatePreview(offset);Image old=preview.Image;preview.Image=bmp;if(old!=null)old.Dispose();
                offsetSummary.Text="左右："+offset.X.ToString("0.0")+" mm\r\n上下："+offset.Y.ToString("0.0")+" mm";
                status.Text=PaperError()??PairInputError()??LabelRenderer.Validate(active,Current())??"印刷できます。用紙サイズと印刷方向を確認してください。";
            });
        }
        Bitmap CreatePreview(PrintOffset offset) {
                Bitmap bmp=new Bitmap(1160,620);
                try { using(Graphics g=Graphics.FromImage(bmp)) {
                    g.Clear(Color.FromArgb(235,238,242));
                    g.ScaleTransform(2,2);
                    // Fit each label independently while preserving its physical aspect ratio.
                    Size mm=LabelCatalog.Millimetres(active); float mmWidth=mm.Width, mmHeight=mm.Height;
                    float scale=Math.Min(550f/mmWidth,275f/mmHeight), width=mmWidth*scale, height=mmHeight*scale;
                    float left=(580-width)/2, top=30+(275-height)/2;
                    string previewCaption=LabelCatalog.Items[active].UnknownSize?"サイズ未指定（仕様確認中）":LabelCatalog.Items[active].Small?"小：50 × 24 mm":"大：80 × 50 mm（用紙幅50・カット長80 mm）";
                    if(BigNameLabel.IsBig(LabelCatalog.Items[active])) previewCaption="大名前ラベル：200 × 100 mm（"+BigNameLabel.PrinterName+"・用紙 100 × 200 mm）";
                    if(DeptNamePairLabel.IsDeptNamePair(LabelCatalog.Items[active])) previewCaption="部署・氏名2段：100 × 24 mm（左右 50 × 24 mm・"+BigNameLabel.PrinterName+"）";
                    using(Font caption=new Font("Yu Gothic UI",10,FontStyle.Bold,GraphicsUnit.Pixel))
                        g.DrawString(previewCaption,caption,Brushes.Black,12,8);
                    string colorName=LabelCatalog.ColorName(active,Current());
                    if(colorName!="") {
                        using(Brush colorBrush=new SolidBrush(LabelCatalog.Swatch(colorName))) g.FillRectangle(colorBrush,430,4,138,22);
                        g.DrawRectangle(Pens.Gray,430,4,138,22);
                        using(Font colorFont=new Font("Yu Gothic UI",11,FontStyle.Bold,GraphicsUnit.Pixel)) g.DrawString("ラベル色："+colorName,colorFont,Brushes.Black,438,8);
                    }
                    using(Brush paperBrush=new SolidBrush(LabelCatalog.Swatch(colorName))) g.FillRectangle(paperBrush,left,top,width,height);
                    GraphicsState state=g.Save();
                    g.SetClip(new RectangleF(left,top,width,height));
                    g.TranslateTransform(left,top); g.ScaleTransform(scale*0.254f,scale*0.254f);
                    g.TranslateTransform((float)offset.X/.254f,(float)offset.Y/.254f);
                    LabelRenderer.Draw(g,active,Current());
                    g.Restore(state);
                    using(Pen outline=new Pen(Color.FromArgb(90,100,110),1)) g.DrawRectangle(outline,left,top,width,height);
                } }
                catch { bmp.Dispose(); throw; }

            return bmp;
        }
        void OpenOffset() {
            string key=OffsetKey; using(OffsetDialog dlg=new OffsetDialog(document.PrinterSettings.PrinterName+"\r\n"+customers.Text+" ／ "+formats.Text+" ／ "+LabelCatalog.Items[active].Placement,preferences.Get(key),CreatePreview,delegate(PrintOffset p) {
                if(!Check()) return; if(IsActivePair()) RememberPairInputs(); short oldCopies=document.PrinterSettings.Copies; try {temporaryOffset=p;document.PrinterSettings.Copies=1;document.Print();} finally {temporaryOffset=null;document.PrinterSettings.Copies=oldCopies;}
            },delegate(PrintOffset p) {preferences.Set(key,p);})) dlg.ShowDialog(this); UpdatePreview();
        }
        /// <summary>今選んでいるプリンターの Windows「印刷設定」を開く。閉じたら同じプリンターを読み直し、選んでいた用紙は残す。</summary>
        void OpenPrinterDriverSettings(Button button)
        {
            if(isPrinting) return;
            string name=document.PrinterSettings.PrinterName??"";
            if(name.Trim().Length==0 || !document.PrinterSettings.IsValid) {
                MessageBox.Show(this,"プリンター「"+name+"」の印刷設定を開けません。\r\nプリンターを選んでから、もう一度押してください。","プリンター設定",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            button.Enabled=false;
            button.Update();
            try {
                try {
                    ProcessStartInfo start=new ProcessStartInfo();
                    start.FileName="rundll32.exe";
                    start.Arguments="printui.dll,PrintUIEntry /e /n \""+name.Replace("\"","")+"\"";
                    start.UseShellExecute=false;
                    start.CreateNoWindow=true;
                    using(Process proc=Process.Start(start)) {
                        if(proc==null) throw new InvalidOperationException("印刷設定を起動できませんでした。");
                        proc.WaitForExit();
                    }
                } catch(Exception ex) {
                    MessageBox.Show(this,"プリンター「"+name+"」の印刷設定を開けませんでした。\r\n"+ex.Message,"プリンター設定",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return;
                }
                PaperSize keep=document.DefaultPageSettings.PaperSize;
                document.PrinterSettings.PrinterName=name;
                document.DefaultPageSettings=document.PrinterSettings.DefaultPageSettings;
                if(keep!=null) {
                    foreach(PaperSize paper in document.PrinterSettings.PaperSizes)
                        if(paper.PaperName==keep.PaperName && paper.Width==keep.Width && paper.Height==keep.Height) {
                            document.DefaultPageSettings.PaperSize=paper;
                            break;
                        }
                }
                SyncPrinter();
            } finally {
                button.Enabled=!isPrinting;
            }
        }
        void SelectPrinter()
        {
            if(changing || printers.SelectedItem==null) return;
            Safe(delegate { bool landscape=document.DefaultPageSettings.Landscape; document.PrinterSettings.PrinterName=printers.SelectedItem.ToString(); document.DefaultPageSettings=document.PrinterSettings.DefaultPageSettings; document.DefaultPageSettings.Landscape=landscape; LoadPapers(); });
        }
        void SyncPrinter(bool initial=false)
        {
            changing=true; printers.SelectedItem=document.PrinterSettings.PrinterName; changing=false; LoadPapers(initial);
        }
        void LoadPapers() { LoadPapers(true); }
        void LoadPapers(bool initial)
        {
            changing=true;
            try {
                papers.Items.Clear(); papers.DisplayMember="PaperName";
                if(!document.PrinterSettings.IsValid) { status.Text="プリンターがありません。ラベルの内容は確認できます。"; return; }
                foreach(PaperSize p in document.PrinterSettings.PaperSizes) papers.Items.Add(p);
                PaperSize current=document.DefaultPageSettings.PaperSize;
                PaperSize chosen=initial?ChoosePaper(papers.Items,active):null;
                if(chosen==null) { foreach(PaperSize p in papers.Items) if(p.PaperName==current.PaperName && p.Width==current.Width && p.Height==current.Height) { chosen=p; break; } }
                if(chosen==null) { chosen=current; papers.Items.Add(chosen); }
                if(chosen!=null) { papers.SelectedItem=chosen; document.DefaultPageSettings.PaperSize=chosen; }
            } finally { changing=false; }
            UpdatePreview();
        }
        static PaperSize ChoosePaper(System.Collections.IEnumerable available,int kind)
        {
            if(kind<0 || kind>=LabelCatalog.Items.Length) return null;
            if(BigNameLabel.IsBig(LabelCatalog.Items[kind])) return BigNameLabel.ChoosePaper(available);
            if(DeptNamePairLabel.IsDeptNamePair(LabelCatalog.Items[kind])) return DeptNamePairLabel.ChoosePaper(available);
            return PrintDocumentBatchJobSender.ChoosePaper(available,LabelCatalog.Items[kind].Small);
        }
        static bool LandscapeForKind(int kind)
        {
            if(kind<0 || kind>=LabelCatalog.Items.Length) return false;
            if(BigNameLabel.IsBig(LabelCatalog.Items[kind])) return false;
            if(DeptNamePairLabel.IsDeptNamePair(LabelCatalog.Items[kind])) return false;
            return kind==2 || kind==3 || LabelCatalog.Items[kind].Layout=="QR";
        }
        string PaperError()
        {
            if(!document.PrinterSettings.IsValid) return "プリンターを選択してください。";
            if(papers.SelectedItem==null) return "用紙を選択してください。";
            if(active>=0 && active<LabelCatalog.Items.Length && BigNameLabel.IsBig(LabelCatalog.Items[active])) {
                if(!BigNameLabel.IsPaperOk(papers.SelectedItem as PaperSize))
                    return "用紙が 100 × 200mm ではありません。プリンター「"+BigNameLabel.PrinterName+"」の用紙に 100 × 200mm（縦）を登録してください。";
                string fontError=BigNameLabel.MissingFontMessage(LabelCatalog.Items[active]);
                if(fontError!=null) return fontError;
            }
            if(active>=0 && active<LabelCatalog.Items.Length && DeptNamePairLabel.IsDeptNamePair(LabelCatalog.Items[active]) && !DeptNamePairLabel.IsPaperOk(papers.SelectedItem as PaperSize))
                return "用紙が 100 × 24mm ではありません。プリンター「"+BigNameLabel.PrinterName+"」の用紙に 100 × 24mm（横）を登録してください。";
            return null;
        }
        /// <summary>BigName と部署・氏名2段のときだけ TSC TTP-247 へ切り替え、ほかの形式に戻るときは元のプリンターへ戻す。changing 中に呼ぶ（SelectPrinter は呼ばない）。</summary>
        void ApplyAutoPrinter(LabelSpec spec)
        {
            if(BigNameLabel.IsBig(spec) || DeptNamePairLabel.IsDeptNamePair(spec)) {
                string target=BigNameLabel.FindPrinter();
                if(target==null) {
                    string paper=DeptNamePairLabel.IsDeptNamePair(spec)?"100 × 24mm（横）":"100 × 200mm（縦）";
                    MessageBox.Show(this,"プリンター「"+BigNameLabel.PrinterName+"」が見つかりません。\r\nこのパソコンにプリンタードライバーを入れて、用紙「"+paper+"」を登録してください。\r\nプリンターはそのままにしています。この状態では印刷できません。","プリンターの確認",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return;
                }
                if(!string.Equals(document.PrinterSettings.PrinterName, target, StringComparison.OrdinalIgnoreCase)) {
                    if(printerBeforeAuto==null) printerBeforeAuto=document.PrinterSettings.PrinterName;
                    document.PrinterSettings.PrinterName=target;
                    document.DefaultPageSettings=document.PrinterSettings.DefaultPageSettings;
                    printers.SelectedItem=target;
                }
                return;
            }
            if(printerBeforeAuto==null) return;
            string back=printerBeforeAuto;
            printerBeforeAuto=null;
            foreach(string name in PrinterSettings.InstalledPrinters) if(name==back) {
                document.PrinterSettings.PrinterName=back;
                document.DefaultPageSettings=document.PrinterSettings.DefaultPageSettings;
                printers.SelectedItem=back;
                break;
            }
        }
        bool Check()
        {
            string error=LabelRenderer.Validate(active,Current());
            if(error==null) error=PairInputError();
            if(error==null) error=PaperError();
            if(error!=null) { MessageBox.Show(this,error,"入力の確認",MessageBoxButtons.OK,MessageBoxIcon.Information); return false; }
            document.DocumentName="ネームラベル - "+LabelCatalog.Customers[LabelCatalog.Items[active].Customer]+" - "+LabelCatalog.Items[active].Format; return true;
        }
        /// <summary>通常印刷と同じ画面内容をタスクへ。色確認用区分はタスクでは必須。</summary>
        void AddCurrentToBatchTasks()
        {
            if(active<0) { MessageBox.Show(this,"ラベル形式を選んでください。","タスクに追加"); return; }
            LabelData data=Current();
            string error=BatchValidation.ValidateForTask(active,data);
            if(error!=null) { MessageBox.Show(this,error,"タスク登録の入力確認",MessageBoxButtons.OK,MessageBoxIcon.Information); return; }
            BatchTask task=CreateBatchTaskFromUi(active,data);
            BatchTaskStore store=new BatchTaskStore(BatchTaskStore.DefaultPath());
            store.Add(task);
            status.Text="タスクに追加しました（"+task.CustomerName+"／"+task.Data.Person+"／色:"+task.ColorGroup+"）";
            if(MessageBox.Show(this,"タスクに追加しました。タスク一覧を開きますか？","タスクに追加",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)
                OpenBatchTasks();
        }
        void OpenBatchTasks()
        {
            isPrinting = true;
            try {
                BatchTaskStore store=new BatchTaskStore(BatchTaskStore.DefaultPath());
                using(BatchTaskForm dlg=new BatchTaskForm(store,EnrichBatchTaskFromUi,new PrintDocumentBatchJobSender()))
                    dlg.ShowDialog(this);
            } finally { isPrinting = false; }
            UpdatePreview();
        }
        void PopulateKindsCombo()
        {
            kinds.Items.Clear();
            for(int i=0; i<LabelCatalog.Items.Length; i++) {
                if(i<4 && !LabelCatalog.UsingDynamicCatalog) kinds.Items.Add(LabelRenderer.Titles[i]);
                else kinds.Items.Add(LabelCatalog.Items[i].Format ?? "");
            }
        }
        public void SetInitialSourceResult(NameSourceFetchResult result)
        {
            lastSourceResult = result;
            UpdateSourceStatusLabel();
            if(result != null && result.FromCache) {
                string dt = result.FetchedAt.HasValue ? result.FetchedAt.Value.ToLocalTime().ToString("yyyy/MM/dd HH:mm") : "不明";
                status.Text = "サーバーへ接続できなかったため、保存済みキャッシュを使用しています（最終取得: " + dt + "）。";
            }
        }
        void UpdateSourceStatusLabel()
        {
            if(lastSourceResult == null) { sourceStatus.Text = ""; return; }
            string dt = lastSourceResult.FetchedAt.HasValue
                ? lastSourceResult.FetchedAt.Value.ToLocalTime().ToString("yyyy/MM/dd HH:mm")
                : "不明";
            if(lastSourceResult.FromCache) {
                sourceStatus.ForeColor = Color.FromArgb(160, 70, 0);
                sourceStatus.Text = "キャッシュ使用中\r\n最終取得:\r\n" + dt;
            } else {
                sourceStatus.ForeColor = Color.FromArgb(40, 95, 50);
                sourceStatus.Text = "最新データ\r\n最終取得:\r\n" + dt;
            }
        }
        void ReloadNameSource()
        {
            if(isPrinting) {
                MessageBox.Show(this, "印刷中は再読み込みできません。印刷が終わってから実行してください。", "再読み込み", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string apiKey = NameSourceClient.LoadApiKey();
            if(string.IsNullOrEmpty(apiKey)) {
                string entered;
                if(!NameSourceClient.PromptApiKey(this, false, out entered)) return;
                NameSourceClient.SaveApiKey(entered);
                apiKey = entered;
            }
            Cursor prevCursor = Cursor;
            Cursor = Cursors.WaitCursor;
            try {
                NameSourceFetchResult res = NameSourceClient.Fetch(apiKey);
                if(!res.Success) {
                    MessageBox.Show(this, res.ErrorMessage, "再読み込み", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if(isPrinting) return;
                LoadedCatalog loaded = NameSourceLoader.ParseJson(res.Json);
                if(isPrinting) return;
                ApplyReloadedCatalog(loaded, res);
            } catch(Exception ex) {
                MessageBox.Show(this, "再読み込みに失敗しました。\r\n" + ex.Message, "再読み込み", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            } finally {
                Cursor = prevCursor;
            }
        }
        void ChangeApiKeyAndReload()
        {
            string entered;
            if(!NameSourceClient.PromptApiKey(this, false, out entered)) return;
            try {
                NameSourceClient.SaveApiKey(entered);
            } catch(Exception ex) {
                MessageBox.Show(this, "APIキーを保存できませんでした。\r\n" + ex.Message, "APIキーの変更", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if(!isPrinting) ReloadNameSource();
            else status.Text = "APIキーを保存しました。印刷が終わってから「再読み込み」を押してください。";
        }
        void ApplyReloadedCatalog(LoadedCatalog loaded, NameSourceFetchResult res)
        {
            string prevCustomer = active >= 0 && active < LabelCatalog.Items.Length && LabelCatalog.Items[active].Customer >= 0 && LabelCatalog.Items[active].Customer < LabelCatalog.Customers.Length
                ? LabelCatalog.Customers[LabelCatalog.Items[active].Customer] : "";
            string prevFormat = active >= 0 && active < LabelCatalog.Items.Length ? (LabelCatalog.Items[active].Format ?? "") : "";
            LabelData prevData = active >= 0 && active < drafts.Length ? Current() : null;

            LabelCatalog.ApplyDynamicCatalog(loaded);
            lastFormats = new int[LabelCatalog.Customers.Length];
            drafts = new LabelData[LabelCatalog.Items.Length];
            for(int i=0; i<drafts.Length; i++) drafts[i] = new LabelData { Header = LabelCatalog.Items[i].Heading };

            int nextKind = 0;
            if(!string.IsNullOrEmpty(prevCustomer)) {
                int cIdx = Array.IndexOf(LabelCatalog.Customers, prevCustomer);
                if(cIdx >= 0 && !LabelCatalog.IsHiddenCustomer(cIdx)) {
                    int[] cKinds = LabelCatalog.ForCustomer(cIdx);
                    if(cKinds.Length > 0) {
                        nextKind = cKinds[0];
                        for(int i=0; i<cKinds.Length; i++) {
                            if(LabelCatalog.Items[cKinds[i]].Format == prevFormat) { nextKind = cKinds[i]; break; }
                        }
                    }
                }
            }
            if(prevData != null && nextKind >= 0 && nextKind < drafts.Length) drafts[nextKind] = prevData;

            changing = true;
            try {
                PopulateKindsCombo();
                FillCustomerItems("");
                deptColor.Items.Clear();
                deptColor.Items.AddRange(LabelCatalog.AllLabelColors());
                active = -1;
            } finally { changing = false; }

            if(kinds.Items.Count > 0) {
                kinds.SelectedIndex = Math.Min(nextKind, kinds.Items.Count - 1);
                if(active < 0) SwitchKind();
            }
            lastSourceResult = res;
            UpdateSourceStatusLabel();
            string dt = res.FetchedAt.HasValue ? res.FetchedAt.Value.ToLocalTime().ToString("yyyy/MM/dd HH:mm") : "";
            if(res.FromCache) {
                status.Text = "サーバーへ接続できなかったためキャッシュを維持しています（最終取得: " + dt + "）。";
            } else if(res.NotModified) {
                status.Text = "最新の状態です（変更なし・" + dt + "）。";
            } else {
                status.Text = "ラベル定義を再読み込みしました（" + LabelCatalog.Items.Length + "形式・" + dt + "）。";
            }
        }
        BatchTask CreateBatchTaskFromUi(int kind, LabelData data)
        {
            LabelSpec spec=LabelCatalog.Items[kind];
            PaperSize paper=document.DefaultPageSettings.PaperSize;
            PrintOffset offset=CurrentOffset();
            return new BatchTask {
                Kind=kind,
                CustomerName=LabelCatalog.Customers[spec.Customer],
                FormatName=spec.Format,
                Small=spec.Small,
                Data=LabelDataSnapshot.From(data),
                PrinterName=document.PrinterSettings.PrinterName??"",
                PaperName=paper!=null?paper.PaperName:"",
                PaperWidth=paper!=null?paper.Width:0,
                PaperHeight=paper!=null?paper.Height:0,
                Landscape=document.DefaultPageSettings.Landscape,
                OffsetX=offset.X, OffsetY=offset.Y,
                Copies=(short)copies.Value,
                ColorGroup=BatchValidation.IssueColorGroup(kind,data,clientColor.Visible?clientColor.Text:null),
                Status=BatchTaskStatus.Pending
            };
        }
        BatchTask EnrichBatchTaskFromUi(BatchTask task)
        {
            // 取込時に現在のプリンタと、タスク形式（大/小・向き）に合う用紙・オフセットを付与
            System.Collections.IEnumerable available=papers.Items.Count>0
                ? (System.Collections.IEnumerable)papers.Items
                : (document.PrinterSettings.IsValid ? (System.Collections.IEnumerable)document.PrinterSettings.PaperSizes : null);
            PaperSize paper=PrintDocumentBatchJobSender.ChoosePaper(available,task.Small)
                ?? document.DefaultPageSettings.PaperSize;
            PrintOffset offset=(task.Kind>=0 && task.Kind<LabelCatalog.Items.Length)
                ? preferences.Get(OffsetKeyFor(task.Kind))
                : CurrentOffset();
            task.PrinterName=document.PrinterSettings.PrinterName??"";
            task.PaperName=paper!=null?paper.PaperName:"";
            task.PaperWidth=paper!=null?paper.Width:0;
            task.PaperHeight=paper!=null?paper.Height:0;
            task.Landscape=LandscapeForKind(task.Kind);
            task.OffsetX=offset.X; task.OffsetY=offset.Y;
            return task;
        }
        bool IsPairKind(int kind)
        {
            return kind>=0 && kind<LabelCatalog.Items.Length && DeptNamePairLabel.IsDeptNamePair(LabelCatalog.Items[kind]);
        }
        bool IsActivePair() { return IsPairKind(active); }
        void SetupPairGrid()
        {
            pairGrid.Visible=false;
            pairGrid.SetBounds(LeftX, HeaderLabelTop, PreviewX-LeftX-8, 280);
            pairGrid.AllowUserToAddRows=false;
            pairGrid.AllowUserToDeleteRows=false;
            pairGrid.RowHeadersVisible=false;
            pairGrid.SelectionMode=DataGridViewSelectionMode.CellSelect;
            pairGrid.MultiSelect=false;
            pairGrid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
            pairGrid.Font=new Font("Yu Gothic UI", 9f);
            pairGrid.EditMode=DataGridViewEditMode.EditOnEnter;
            DataGridViewComboBoxColumn tier=new DataGridViewComboBoxColumn();
            tier.HeaderText="段"; tier.Width=46; tier.FlatStyle=FlatStyle.Flat;
            tier.Items.AddRange(new object[]{"2段","1段"});
            DataGridViewComboBoxColumn dept=new DataGridViewComboBoxColumn();
            dept.HeaderText="部署名"; dept.Width=72; dept.FlatStyle=FlatStyle.Flat;
            DataGridViewComboBoxColumn title=new DataGridViewComboBoxColumn();
            title.HeaderText="役職（任意）"; title.Width=64; title.FlatStyle=FlatStyle.Flat;
            DataGridViewTextBoxColumn name=new DataGridViewTextBoxColumn();
            name.HeaderText="氏名"; name.Width=62; name.MaxInputLength=40;
            DataGridViewTextBoxColumn count=new DataGridViewTextBoxColumn();
            count.HeaderText="枚数"; count.Width=36; count.MaxInputLength=2;
            DataGridViewButtonColumn delete=new DataGridViewButtonColumn();
            delete.HeaderText="削除"; delete.Text="削除"; delete.UseColumnTextForButtonValue=true; delete.Width=36;
            pairGrid.Columns.AddRange(new DataGridViewColumn[]{tier, dept, title, name, count, delete});
            pairGrid.DataError+=delegate(object sender, DataGridViewDataErrorEventArgs e) { e.ThrowException=false; };
            pairGrid.EditingControlShowing+=delegate(object sender, DataGridViewEditingControlShowingEventArgs e) {
                ComboBox box=e.Control as ComboBox;
                if(box==null) return;
                int col=pairGrid.CurrentCell==null?-1:pairGrid.CurrentCell.ColumnIndex;
                box.MaxLength=40;
                if(col==1 || col==2) {
                    box.DropDownStyle=ComboBoxStyle.DropDown;
                    box.AutoCompleteMode=AutoCompleteMode.SuggestAppend;
                    box.AutoCompleteSource=AutoCompleteSource.ListItems;
                } else {
                    box.DropDownStyle=ComboBoxStyle.DropDownList;
                    box.AutoCompleteMode=AutoCompleteMode.None;
                }
            };
            pairGrid.CellValidating+=delegate(object sender, DataGridViewCellValidatingEventArgs e) {
                if(e.ColumnIndex!=1 && e.ColumnIndex!=2) return;
                DataGridViewComboBoxColumn column=pairGrid.Columns[e.ColumnIndex] as DataGridViewComboBoxColumn;
                string text=e.FormattedValue==null?"":e.FormattedValue.ToString();
                if(column!=null && !column.Items.Contains(text)) column.Items.Add(text);
            };
            pairGrid.CurrentCellDirtyStateChanged+=delegate {
                if(pairGrid.IsCurrentCellDirty) pairGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            pairGrid.CellValueChanged+=delegate { if(!changing && !pairRefreshing && pairGrid.Visible) { SyncPairScreen(); Safe(UpdateSample); UpdatePreview(); } };
            pairGrid.CellContentClick+=delegate(object sender, DataGridViewCellEventArgs e) {
                if(e.RowIndex<0 || e.ColumnIndex!=5) return;
                if(pairGrid.IsCurrentCellDirty) pairGrid.EndEdit();
                if(e.RowIndex>=pairGrid.Rows.Count) return;
                pairGrid.Rows.RemoveAt(e.RowIndex);
                SyncPairScreen(); Safe(UpdateSample); UpdatePreview();
            };
            Controls.Add(pairGrid);
            pairAddRow.Text="＋"; pairAddRow.Visible=false;
            pairAddRow.SetBounds(LeftX, pairGrid.Bottom+6, 36, 28);
            pairAddRow.Click+=delegate {
                if(changing) return;
                pairGrid.EndEdit();
                RememberPairInputs();
                changing=true;
                try { pairGrid.Rows.Add("2段", "", "", "", "3"); }
                finally { changing=false; }
                RefreshPairCombos();
                SyncPairScreen(); Safe(UpdateSample); UpdatePreview();
            };
            Controls.Add(pairAddRow);
        }
        void ApplyPairChrome(LabelSpec spec)
        {
            bool pair=DeptNamePairLabel.IsDeptNamePair(spec);
            if(pair) {
                foreach(Control control in new Control[]{header, headerLabel, role, roleLabel, person, personLabel, personSpaceNote, lowerPerson, lowerPersonLabel, number, numberLabel, department, jobTitle, jobTitleLabel, nameOnly, colorDepartment, deptColor, deptColorLabel, numberPart1, numberPart2, numberPart3, codeHyphen1, codeHyphen2, headerFont, roleFont, personFont, lowerPersonFont, numberFont, headerFontUnit, roleFontUnit, personFontUnit, lowerPersonFontUnit, numberFontUnit, digits, emphasize, clearEmphasis, emphasisGuide})
                    control.Visible=false;
                copies.Visible=false;
                if(copiesCaption!=null) copiesCaption.Visible=false;
                if(addTaskButton!=null) addTaskButton.Enabled=false;
                int top=formatMemo.Visible?formatMemo.Bottom+8:HeaderLabelTop;
                int height=Math.Max(120, LegendTop-top-40);
                pairGrid.SetBounds(LeftX, top, PreviewX-LeftX-8, height);
                pairAddRow.SetBounds(LeftX, pairGrid.Bottom+4, 36, 28);
                pairGrid.Visible=true;
                pairAddRow.Visible=true;
                pairGrid.BringToFront();
                pairAddRow.BringToFront();
                LoadPairGrid(active);
            } else {
                pairGrid.Visible=false;
                pairAddRow.Visible=false;
                copies.Visible=true;
                if(copiesCaption!=null) copiesCaption.Visible=true;
                if(addTaskButton!=null) addTaskButton.Enabled=true;
                DeptNamePairLabel.ScreenRows=null;
            }
        }
        void LoadPairGrid(int kind)
        {
            changing=true;
            try {
                pairGrid.Rows.Clear();
                RefreshPairCombos();
                System.Collections.Generic.List<DeptNamePairEntry> saved;
                if(!pairByKind.TryGetValue(kind, out saved) || saved.Count==0) pairGrid.Rows.Add("2段", "", "", "", "3");
                else foreach(DeptNamePairEntry row in saved) {
                    EnsurePairItem(1, row.Department??"");
                    EnsurePairItem(2, row.Title??"");
                    pairGrid.Rows.Add(row.TwoTier?"2段":"1段", row.Department??"", row.Title??"", row.Person??"", row.Copies.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            } finally { changing=false; }
            SyncPairScreen();
        }
        void SavePairGrid(int kind)
        {
            if(pairGrid==null) return;
            pairByKind[kind]=ReadPairRows();
        }
        void RefreshPairCombos()
        {
            LabelSpec spec=active>=0 && active<LabelCatalog.Items.Length?LabelCatalog.Items[active]:null;
            FillPairCombo(1, DeptNamePairLabel.DepartmentChoices(spec));
            FillPairCombo(2, DeptNamePairLabel.TitleChoices(spec));
        }
        void EnsurePairItem(int column, string text)
        {
            DataGridViewComboBoxColumn combo=pairGrid.Columns[column] as DataGridViewComboBoxColumn;
            if(combo!=null && text!=null && !combo.Items.Contains(text)) combo.Items.Add(text);
        }
        void FillPairCombo(int column, string[] values)
        {
            DataGridViewComboBoxColumn combo=pairGrid.Columns[column] as DataGridViewComboBoxColumn;
            if(combo==null) return;
            combo.Items.Clear();
            if(values!=null) foreach(string value in values) if(!combo.Items.Contains(value)) combo.Items.Add(value);
            if(!combo.Items.Contains("")) combo.Items.Insert(0, "");
            foreach(DataGridViewRow row in pairGrid.Rows) {
                object current=row.Cells[column].Value;
                string text=current==null?"":current.ToString();
                if(!combo.Items.Contains(text)) combo.Items.Add(text);
            }
        }
        System.Collections.Generic.List<DeptNamePairEntry> ReadPairRows()
        {
            System.Collections.Generic.List<DeptNamePairEntry> rows=new System.Collections.Generic.List<DeptNamePairEntry>();
            if(!pairGrid.Visible) {
                System.Collections.Generic.List<DeptNamePairEntry> saved;
                if(active>=0 && pairByKind.TryGetValue(active, out saved)) return saved;
                return rows;
            }
            if(pairGrid.IsCurrentCellDirty) pairGrid.EndEdit();
            foreach(DataGridViewRow gridRow in pairGrid.Rows) {
                if(gridRow.IsNewRow) continue;
                DeptNamePairEntry row=new DeptNamePairEntry();
                string tier=CellText(gridRow, 0);
                row.TwoTier=tier!="1段";
                row.Department=CellText(gridRow, 1).Replace('　',' ').Trim();
                row.Title=CellText(gridRow, 2).Replace('　',' ').Trim();
                row.Person=CellText(gridRow, 3).Replace('　',' ').Trim();
                int copies;
                if(!int.TryParse(CellText(gridRow, 4).Trim(), out copies)) copies=0;
                row.Copies=copies;
                rows.Add(row);
            }
            return rows;
        }
        static string CellText(DataGridViewRow row, int column)
        {
            object value=row.Cells[column].Value;
            return value==null?"":value.ToString();
        }
        bool pairRefreshing;
        void SyncPairScreen()
        {
            if(pairRefreshing) return;
            pairRefreshing=true;
            try {
                System.Collections.Generic.List<DeptNamePairEntry> rows=ReadPairRows();
                DeptNamePairLabel.ScreenRows=rows.ToArray();
                if(active>=0) pairByKind[active]=rows;
            } finally { pairRefreshing=false; }
        }
        string PairInputError()
        {
            if(!IsActivePair()) return null;
            return DeptNamePairLabel.Validate(ReadPairRows());
        }
        void RememberPairInputs()
        {
            System.Collections.Generic.List<DeptNamePairEntry> rows=ReadPairRows();
            System.Collections.Generic.List<string> departments=new System.Collections.Generic.List<string>();
            System.Collections.Generic.List<string> titles=new System.Collections.Generic.List<string>();
            foreach(DeptNamePairEntry row in rows) {
                if(!string.IsNullOrWhiteSpace(row.Department)) departments.Add(row.Department);
                if(!string.IsNullOrWhiteSpace(row.Title)) titles.Add(row.Title);
            }
            DeptNamePairLabel.Remember(departments, titles);
            RefreshPairCombos();
        }
        void PrintPage(object sender, PrintPageEventArgs e)
        {
            if(IsActivePair()) {
                if(pairSlots==null) pairSlots=DeptNamePairLabel.Expand(ReadPairRows());
                PrintDocument doc=sender as PrintDocument;
                bool guides=doc!=null && doc.PrintController is PreviewPrintController;
                e.HasMorePages=DeptNamePairLabel.DrawPrintPage(e.Graphics, pairSlots, pairPage, CurrentOffset(), guides);
                pairPage++;
                if(!e.HasMorePages) { pairSlots=null; pairPage=0; }
                return;
            }
            LabelRenderer.PrintLabel(e.Graphics,e.PageBounds,active,Current(),CurrentOffset()); e.HasMorePages=false;
        }
        void Safe(Action action)
        {
            try { action(); } catch(Exception ex) { status.Text="処理できませんでした: "+ex.Message; }
        }
    }
    static class Program
    {
        [STAThread] static int Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try {
                if(args.Length>=1 && args[0]=="--verify-barcode") {
                    string folder=args.Length>=2?Path.GetFullPath(args[1]):Path.Combine(Path.GetTempPath(),"UnifiedNameLabels-barcode-verify");
                    BarcodeRenderer.VerifyRepresentativeSamples(folder);
                    return 0;
                }
                string settings=args.Length==2 && args[0].StartsWith("--verify")?Path.Combine(Path.GetFullPath(args[1]),"test-settings.xml"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UnifiedNameLabels","settings.xml");
                if(args.Length==2 && args[0]=="--verify-generic") {
                    using(GenericLabelForm generic=new GenericLabelForm(new UserSettings(settings))) generic.Verify(args[1]);
                    return 0;
                }
                NameSourceClient.EnsureTlsConfigured();
                string apiKey = NameSourceClient.LoadApiKey();
                NameSourceFetchResult cachedCheck;
                if(string.IsNullOrEmpty(apiKey) && !NameSourceClient.TryLoadCache(out cachedCheck)) {
                    string entered;
                    if(NameSourceClient.PromptApiKey(null, true, out entered)) {
                        NameSourceClient.SaveApiKey(entered);
                        apiKey = entered;
                    }
                }
                NameSourceFetchResult startupSource = NameSourceClient.Fetch(apiKey);
                if(!startupSource.Success && startupSource.Unauthorized) {
                    string entered;
                    if(NameSourceClient.PromptApiKey(null, false, out entered)) {
                        NameSourceClient.SaveApiKey(entered);
                        startupSource = NameSourceClient.Fetch(entered);
                    }
                }
                if(!startupSource.Success) {
                    MessageBox.Show(
                        startupSource.ErrorMessage + "\r\n\r\n指示書デスクのサーバー接続と APIキーを確認してから、もう一度起動してください。",
                        "ラベル定義の読み込みエラー",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 1;
                }
                LoadedCatalog loaded;
                try {
                    loaded = NameSourceLoader.ParseJson(startupSource.Json);
                } catch(Exception parseEx) {
                    MessageBox.Show(
                        "ラベル定義の読み込みに失敗しました。\r\n" + parseEx.Message,
                        "ラベル定義の読み込みエラー",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 1;
                }
                LabelCatalog.ApplyDynamicCatalog(loaded);
                using(MainForm form=new MainForm(settings)) {
                    form.SetInitialSourceResult(startupSource);
                    form.Shown += delegate { AutoUpdater.StartCheck(form); };
                    Application.Run(form);
                }
                return 0;
            }
            catch(Exception ex) {
                MessageBox.Show(ex.Message, "起動エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
