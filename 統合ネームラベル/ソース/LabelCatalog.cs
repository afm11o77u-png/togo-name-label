using System;
using System.Drawing;
using System.Collections.Generic;

namespace UnifiedLabels
{
    public sealed class LabelSpec
    {
        public int Customer;
        public string Format, Placement, Family, Heading, Note;
        public bool Small, White;
        public float MaximumFont, HeadingFont;
        public int SourceRow, NumberLength, PreviousSourceRow;
        public string FixedColor="", Reading="", HeaderFamily="", NumberPrefix="", Pending="", ColorCaption="区分";
        public string[] Groups=new string[0], Colors=new string[0], Departments;
        /// <summary>先方指定の手入力色を限定するとき（例: 赤／緑）。null／空＝自由入力。</summary>
        public string[] ClientColorChoices;
        /// <summary>任意役職の選択肢（部署横に併記。ふりがな Role とは別）。空要素＝未選択可。</summary>
        public string[] Titles;
        /// <summary>期生色の1始まり対応表。null＝Groups/Colorsの周期。空文字＝未設定。</summary>
        public string[] CohortColors;
        /// <summary>番号は任意（未入力なら番号行なしで印字。入力時は桁数を検証）。例：弁釜。</summary>
        public bool OptionalNumber;
        /// <summary>「名前のみ」チェックを表示（期生の丸数字・社員番号を印字しない。色は期生で決定）。例：弁釜函館実習生。</summary>
        public bool NameOnlyOption;
        public bool SurnameOnly, SpaceSurname, StrictFont;
        public bool SurnameSizing, ColorFromDepartment, UnknownSize, IndentUpper;
        /// <summary>当該形式だけ MS PGothic 等を太字にする（StyleFor のファミリ一律変更はしない）。</summary>
        public bool ForceBold;
        /// <summary>ふりがなを1文字ずつ半角スペース区切りで印字（既に空白がある場合は二重挿入しない）。</summary>
        public bool SpaceFurigana;
        /// <summary>カタカナ入力のみ受け付ける（漢字印字なしの案内・検証）。</summary>
        public bool KatakanaOnly;
        /// <summary>十勝大福本舗の大ネームなど。氏名を「上段」「下段」の別欄で入力する。下段が空なら上段だけ1段印字。旧タスクの「苗字 名前」は最初のスペースで分ける。</summary>
        public bool SeparateNameLines;
        /// <summary>部署なしで常にラベル色（白・青・緑・赤・黄）を選ぶ。未選択でも印刷可。タスク追加時は必須。形式を変えると選択は残さない。</summary>
        public bool ManualLabelColor;
        /// <summary>完成見本だけこの氏名にする（空なら従来の山田 太郎等）。入力・印刷には使わない。</summary>
        public string SamplePerson="";
        /// <summary>顧客選択肢から除外（契約終了・重複統合）。インデックスと SettingsIdentity は維持。</summary>
        public bool HiddenCustomer;
        public float MiddleNudge;
        // 段サイズ（仕分けExcel）：帯高さmm。0＝サイズ既定（大25/25・小は従来7/14）。
        public float UpperBandMm, MiddleBandMm, LowerBandMm;
        // 帯内の上下揃え（アプリ座標）。既定は中央。
        public StringAlignment UpperLineAlign=StringAlignment.Center, MiddleLineAlign=StringAlignment.Center, LowerLineAlign=StringAlignment.Center;
        // 中・下段の左右揃え（上段は IndentUpper）。
        public StringAlignment MiddleAlign=StringAlignment.Center, LowerAlign=StringAlignment.Center;
        public string ColorGuide="", InputCaption="", SettingsIdentity="";
        // API(spec)から読み込んだ拡張・例外プロパティ（直書きの番号分岐をspec値で置換）
        public bool HasApiSpec;
        public string DefaultColor="", RendererKind="", GarmentSummaryOverride="";
        public bool? ShowNoteBandOverride, RotatePrintOverride, DepartmentFreeInputOverride, GroupAffectsPrintOverride;
        public int PersonMaxLengthOverride, NumberMaxLengthOverride;
        public float DefaultHeadingPtOverride, DefaultRolePtOverride;
        public string[] ManualColorsOverride, ColorDepartmentsOverride, DepartmentColorsOverride;
        // Legacy, Name, Surname, HeadingName, NumberName, SplitNumber
        public string Layout;
        public LabelSpec(int customer,string format,bool small,string layout,string family,string placement,string heading,string note,bool white)
        { Customer=customer; Format=format; Small=small; Layout=layout; Family=family; Placement=placement; Heading=heading; Note=note; White=white; }
        public bool NeedsNumber { get { return Layout=="Legacy" || Layout=="QR" || Layout=="NumberName" || Layout=="SplitNumber" || Layout=="NumberOnly" || Layout=="SizeNumber" || Layout=="PrefixName" || Layout=="DeptNumberName" || Layout=="CohortName" || Layout=="CompanyCodeName"; } }
        public bool NeedsName { get { return Layout!="DeptOnly" && Layout!="Unavailable" && Layout!="SplitNumber" && Layout!="Fixed" && Layout!="FixedSingle" && Layout!="NumberOnly" && Layout!="SizeNumber" && Layout!="Blank"; } }
        /// <summary>会社名／定型／部署など上段テキスト用のpt UIを出す形式。</summary>
        public bool UsesHeaderFont {
            get {
                if(Layout=="Fixed" || Layout=="FixedSingle" || Layout=="Blank" || Layout=="Unavailable") return false;
                if(Layout=="SizeNumber" || Layout=="SplitNumber" || Layout=="NumberOnly") return false;
                if(Layout=="Name" || Layout=="Surname" || Layout=="FreeText" || Layout=="SplitCode" || Layout=="RepeatName" || Layout=="NameParts") return false;
                if(Layout=="InitialName" || Layout=="InitialMixed" || Layout=="MixedName" || Layout=="PrefixName" || Layout=="CohortName" || Layout=="RoleName") return false;
                if(Layout=="NumberName") return false;
                return Layout=="Legacy" || Layout=="QR" || Layout=="HeadingName" || Layout=="DeptName" || Layout=="DeptNumberName"
                    || Layout=="DeptOnly" || Layout=="OptionalHeading" || Layout=="DeptRoleName" || Layout=="DeptFurigana"
                    || Layout=="StarRoman";
            }
        }
        /// <summary>役職／ふりがな／☆／名前1文字など、独立して描画される役職欄用。</summary>
        public bool UsesRoleFont {
            get {
                // Legacy は Umios 札幌・大ネーム（QR）のみ role 欄を出す（よつ葉・だるまは role 非表示で UI 抑止）。
                // Layout=QR（十勝など）も同じ描画経路で役職ptが必要。
                return Layout=="Legacy" || Layout=="QR" || Layout=="RoleName" || Layout=="DeptRoleName" || Layout=="DeptFurigana"
                    || Layout=="StarRoman" || Layout=="InitialName" || Layout=="InitialMixed";
            }
        }
        public bool UsesPersonFont { get { return NeedsName; } }
        /// <summary>番号が独立した文字ランとして描画される形式（氏名行へ結合する Prefix/Cohort は除く）。</summary>
        public bool UsesNumberFont {
            get {
                return Layout=="Legacy" || Layout=="QR" || Layout=="NumberName" || Layout=="SplitNumber" || Layout=="NumberOnly"
                    || Layout=="SizeNumber" || Layout=="DeptNumberName" || Layout=="CompanyCodeName";
            }
        }
    }
    public static partial class LabelCatalog
    {
        // Use the same style for measurement, baseline metrics and final rendering.
        public static FontStyle StyleFor(string family) {
            if(family==null) return FontStyle.Regular;
            string n=family.Normalize(System.Text.NormalizationForm.FormKC);
            if(n.StartsWith("HG丸ゴシック",StringComparison.OrdinalIgnoreCase)) return FontStyle.Bold;
            // MSP明朝 / MS PMincho (catalog + common Japanese spellings after FormKC).
            if(n.IndexOf("PMincho",StringComparison.OrdinalIgnoreCase)>=0
                || n.IndexOf("P明朝",StringComparison.Ordinal)>=0)
                return FontStyle.Bold;
            return FontStyle.Regular;
        }
        public static FontStyle StyleFor(LabelSpec s) {
            if(s!=null && s.ForceBold) return FontStyle.Bold;
            return StyleFor(s==null?null:s.Family);
        }
        public static FontStyle StyleForHeader(LabelSpec s) {
            string family=s!=null && s.HeaderFamily!=""?s.HeaderFamily:(s==null?null:s.Family);
            // 布目など：上段は通常、下段のみ太字（ForceBold は氏名側のみ）。
            if(s!=null && s.ForceBold && (s.HeaderFamily=="" || s.HeaderFamily==s.Family)) return FontStyle.Bold;
            return StyleFor(family);
        }
        /// <summary>部署＋任意役職の印字文言。役職があるときだけ半角スペースで併記。</summary>
        public static string DeptWithTitle(LabelData d) {
            string dept=(d.Header??"").Replace('　',' ').Trim();
            string title=(d.Title??"").Replace('　',' ').Trim();
            if(title=="") return dept;
            if(dept=="") return title;
            return dept+" "+title;
        }
        /// <summary>ふりがなを1文字ずつ半角スペース区切り。既存空白は壊さない。</summary>
        public static string SpaceFuriganaText(string value) {
            if(string.IsNullOrEmpty(value)) return "";
            string t=value.Replace('　',' ').Trim();
            if(t.IndexOf(' ')>=0) return t; // 既に区切りあり→二重挿入しない
            var sb=new System.Text.StringBuilder();
            foreach(char c in t) {
                if(char.IsWhiteSpace(c)) continue;
                if(sb.Length>0) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }
        static bool IsKatakanaText(string value) {
            if(string.IsNullOrWhiteSpace(value)) return false;
            foreach(char c in value.Normalize(System.Text.NormalizationForm.FormKC)) {
                if(char.IsWhiteSpace(c) || c=='ー' || c=='-' || c=='･' || c=='・') continue;
                // カタカナ・半角カタカナのみ
                if(c>=0x30A0 && c<=0x30FF) continue;
                if(c>=0xFF66 && c<=0xFF9F) continue;
                return false;
            }
            return true;
        }
        /// <summary>上段・下段の結合（下段が空なら上段のみ）。全角スペースは半角として扱う。</summary>
        public static string JoinNamePartLines(string upper, string lower) {
            upper=(upper??"").Replace('　',' ').Trim();
            lower=(lower??"").Replace('　',' ').Trim();
            if(lower=="") return upper;
            if(upper=="") return lower;
            return upper+" "+lower;
        }
        /// <summary>別欄形式は HasLowerName があればそれで分解。旧データや小ネームは最初のスペースで分ける。</summary>
        public static void GetNamePartLines(LabelSpec s, LabelData d, out string upper, out string lower) {
            string person=(d==null?"":d.Person??"").Replace('　',' ').Trim();
            if(s!=null && s.SeparateNameLines && d!=null && d.HasLowerName) {
                lower=(d.LowerName??"").Replace('　',' ').Trim();
                if(lower!="") {
                    string suffix=" "+lower;
                    if(person.EndsWith(suffix) && person.Length>suffix.Length) upper=person.Substring(0,person.Length-suffix.Length).Trim();
                    else upper=person;
                } else upper=person;
                return;
            }
            int space=person.IndexOf(' ');
            upper=space<0?person:person.Substring(0,space).Trim();
            lower=space<0?"":person.Substring(space+1).Trim();
        }
        public static bool UsingDynamicCatalog { get; private set; }
        static Dictionary<string, string> DynamicReadings = new Dictionary<string, string>();
        static HashSet<string> DynamicHiddenNames = new HashSet<string>();
        static HashSet<int> DynamicHiddenIndices = new HashSet<int>();

        public static bool TryDynamicReading(string name, out string reading)
        {
            reading = null;
            if (!UsingDynamicCatalog || string.IsNullOrEmpty(name)) return false;
            return DynamicReadings.TryGetValue(name, out reading);
        }

        public static void ApplyDynamicCatalog(LoadedCatalog loaded)
        {
            if (loaded == null || loaded.Items == null || loaded.Items.Length == 0)
                throw new InvalidOperationException("適用するラベル定義が空です。");
            Customers = loaded.Customers ?? new string[0];
            Items = loaded.Items;
            DynamicReadings = loaded.Readings ?? new Dictionary<string, string>();
            DynamicHiddenNames = loaded.HiddenCustomerNames ?? new HashSet<string>();
            DynamicHiddenIndices = loaded.HiddenCustomerIndices ?? new HashSet<int>();
            UsingDynamicCatalog = true;
        }

        /// <summary>顧客選択肢から除外する（契約終了・重複統合）。配列位置は維持。</summary>
        public static bool IsHiddenCustomer(int customer) {
            if(customer<0 || customer>=Customers.Length) return true;
            if(UsingDynamicCatalog) {
                if(DynamicHiddenIndices.Contains(customer)) return true;
                string dn=Customers[customer];
                return string.IsNullOrEmpty(dn) || DynamicHiddenNames.Contains(dn);
            }
            string name=Customers[customer];
            return name=="ホワイトファーム" || name=="あすかHOUSE" || name=="日綜中垣病院" || name=="日通帯広運輸";
        }
        public static bool IsHiddenCustomerName(string name) {
            if(UsingDynamicCatalog) return string.IsNullOrEmpty(name) || DynamicHiddenNames.Contains(name);
            return name=="ホワイトファーム" || name=="あすかHOUSE" || name=="日綜中垣病院" || name=="日通帯広運輸";
        }
        public static string[] Customers=CreateCustomers();
        public static string[] DepartmentNames(int kind) {
            if(Items[kind].Departments!=null) return Items[kind].Departments;
            if(Items[kind].HasApiSpec) return null;
            if(kind==3) return new string[]{"製造課 冷食","製造課 ハムソー","工務課","商品開発課","生産管理課","総務課","調達課","品質保証部"};
            if(kind==21) return new string[]{"製造課(加工)","製造課(食肉)"};
            if(kind==25 || kind==26) return new string[]{"と畜場","加工場"};
            return null;
        }
        public static readonly string[] ColorDepartments={"サラダ","仕分","トリミング","前洗浄","入荷・払出","計量","脱水洗浄","衛生","品質保証室","製造","事務","社長"};
        public static readonly string[] DepartmentColors={"青","青","緑","緑","緑","赤","赤","赤","白","白","白","白"};
        public static string[] ColorGroups(int kind) {
            return Items[kind].Groups;
        }
        /* Previous rules retained here as reference only.
        static string[] PreviousColorGroups(int kind) {
            int customer=Items[kind].Customer;
            if(customer==10) return ColorDepartments;
            if(customer==14) return new string[]{"日中","夜間"};
            if(customer==16) return new string[]{"社員","パート"};
            if(customer==18 && Items[kind].Layout=="Name") return new string[]{"職員","派遣"};
            return new string[0];
        }
        public static string[] GroupColors(int kind) {
            int customer=Items[kind].Customer;
            if(customer==10) return DepartmentColors;
            if(customer==14) return new string[]{"緑","青"};
            if(customer==16) return new string[]{"青","白"};
            if(customer==18 && Items[kind].Layout=="Name") return new string[]{"青","緑"};
            return new string[0];
        }
        */
        public static string[] GroupColors(int kind) { return Items[kind].Colors; }
        /// <summary>部署で色が決まる形式か（部署の直接入力を許可する対象）。性別・区分などは対象外。</summary>
        public static bool DepartmentColorFreeInput(int kind) {
            LabelSpec s=Items[kind];
            if(s.DepartmentFreeInputOverride.HasValue) return s.DepartmentFreeInputOverride.Value;
            if(s.Layout=="CohortName" || s.Layout=="SizeNumber") return false;
            if(s.ColorFromDepartment) return DepartmentNames(kind)!=null;
            return s.Groups!=null && s.Groups.Length>0 && s.ColorCaption=="部署";
        }
        /// <summary>部署を直接入力し、その部署が一覧にない（色が自動で決まらない）とき true。</summary>
        public static bool IsUnlistedDepartment(int kind,LabelData d) {
            if(d==null || !DepartmentColorFreeInput(kind)) return false;
            string g=SelectedGroup(kind,d)??"";
            return g.Trim()!="" && Array.IndexOf(ColorGroups(kind),g)<0;
        }
        /// <summary>部署を持たない手動ラベル色（小川商店・実習生用）。一覧にない部署と同じ白・青・緑・赤・黄。</summary>
        public static readonly string[] ManualLabelColors={"白","青","緑","赤","黄"};
        public static bool IsManualLabelColor(string color) {
            return !string.IsNullOrEmpty(color) && Array.IndexOf(ManualLabelColors,color)>=0;
        }
        /// <summary>アプリ内で使われているラベル色すべて（一覧にない部署の色選択用）。</summary>
        public static string[] AllLabelColors() {
            var found=new List<string>();
            foreach(LabelSpec s in Items) if(s.Colors!=null) foreach(string c in s.Colors) {
                string n=(c??"").Replace("?","").Replace("？","").Trim();
                if(n!="" && n.IndexOf("指定",StringComparison.Ordinal)<0 && !found.Contains(n)) found.Add(n);
            }
            foreach(string c in DepartmentColors) if(!found.Contains(c)) found.Add(c);
            string[] order={"白","青","緑","赤","黄","オレンジ"};
            var result=new List<string>();
            foreach(string c in order) if(found.Contains(c)) result.Add(c);
            foreach(string c in found) if(!result.Contains(c)) result.Add(c);
            return result.ToArray();
        }
        /// <summary>期生の数値化。前後の空白を除き、全角数字（０～９）も半角として受け付ける。</summary>
        public static bool TryCohort(string text,out int value) {
            value=0; if(text==null) return false;
            System.Text.StringBuilder b=new System.Text.StringBuilder();
            foreach(char c in text.Trim().Trim('　')) b.Append(c>='０' && c<='９'?(char)('0'+(c-'０')):c);
            return Int32.TryParse(b.ToString(),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out value);
        }
        public static string SelectedGroup(int kind,LabelData d) {
            if(Items[kind].ColorFromDepartment) return d.Header;
            if(Items[kind].Layout=="CohortName") {
                int n; if(!TryCohort(d.Role,out n) || n<1) return "";
                LabelSpec cs=Items[kind];
                if(cs.CohortColors!=null) {
                    if(n>cs.CohortColors.Length) return "";
                    string color=cs.CohortColors[n-1]??"";
                    if(color=="") return "";
                    // 凡例用 Groups に同じ色の代表名があればそれを返す
                    string[] cols=GroupColors(kind);
                    for(int i=0;i<cols.Length;i++) if(cols[i]==color) return ColorGroups(kind)[i];
                    return n+"期生";
                }
                if(cs.Groups.Length==0) return "";
                return cs.Groups[(n-1)%cs.Groups.Length];
            }
            return d.ColorDepartment;
        }
        public static string ColorName(int kind,LabelData d)
        {
            // 手動ラベル色（部署なし）。未選択は「未指定」（白とは別。印刷は止めない）
            if(Items[kind].ManualLabelColor)
                return d!=null && IsManualLabelColor(d.CustomColor)?d.CustomColor:"未指定";
            // 弁釜実習生（期生）：「ラベル色」欄で選んだ色を期生の色より優先
            if(Items[kind].Layout=="CohortName" && d!=null && !string.IsNullOrEmpty(d.CustomColor)) return d.CustomColor;
            if(Items[kind].Layout=="DeptOnly" && Items[kind].FixedColor=="緑？")return d.Header.Replace(" ","").Replace("　","")=="鮮魚"?"緑？":"先方から指定";
            if(Items[kind].Layout=="CohortName" && Items[kind].CohortColors!=null) {
                int n; if(!TryCohort(d.Role,out n) || n<1) return "未指定";
                if(n>Items[kind].CohortColors.Length) return "未指定";
                string c=Items[kind].CohortColors[n-1]??"";
                return c==""?"未指定":c;
            }
            if(Items[kind].FixedColor!="") return Items[kind].FixedColor;
            string[] groups=ColorGroups(kind);
            // 未選択は「未指定」（白ラベル指定とは別。Swatch は中立の白背景のみ）
            if(groups.Length>0) { int n=Array.IndexOf(groups,SelectedGroup(kind,d)); if(n<0 && IsUnlistedDepartment(kind,d)) return string.IsNullOrEmpty(d.CustomColor)?"未指定":d.CustomColor; return n<0?"未指定":GroupColors(kind)[n]; }
            if(Items[kind].HasApiSpec && !string.IsNullOrEmpty(Items[kind].DefaultColor)) return Items[kind].DefaultColor;
            if(!Items[kind].HasApiSpec && (kind==20 || kind==23 || kind==24)) return "緑";
            return Items[kind].White?"白":"先方から指定";
        }
        /// <summary>Groups の値が印字内容にも使われるか（色確認専用なら false）。</summary>
        public static bool ColorGroupAffectsPrint(int kind) {
            LabelSpec s=Items[kind];
            if(s.GroupAffectsPrintOverride.HasValue) return s.GroupAffectsPrintOverride.Value;
            // SizeNumber: サイズ文字列が印字。CohortName: 期生が印字。ColorFromDepartment: 部署が印字。
            return s.Layout=="SizeNumber" || s.Layout=="CohortName" || s.ColorFromDepartment;
        }
        public static Color Swatch(string name) { name=name.Replace("?","").Replace("？","").Trim();return name=="青"?Color.LightSkyBlue:name=="緑"?Color.LightGreen:name=="赤"?Color.LightCoral:name=="黄"?Color.LightYellow:name=="オレンジ"?Color.PeachPuff:Color.White; }
        const string R="HG丸ｺﾞｼｯｸM-PRO", P="MS PGothic";
        public static LabelSpec[] Items=CreateItems();
        public static int[] ForCustomer(int customer)
        { List<int> found=new List<int>(); for(int i=0;i<Items.Length;i++) if(Items[i].Customer==customer) found.Add(i); return found.ToArray(); }
        /// <summary>複数形式の顧客向け。Placement の衣類側と形式名（大/小ネーム等）から「白衣：大ネーム　白下：小ネーム」を組み立てる。1形式のみは空。</summary>
        public static string GarmentSummary(int customer)
        {
            int[] ids=ForCustomer(customer);
            if(ids.Length<=1) return "";
            if(Items[ids[0]].HasApiSpec && !string.IsNullOrEmpty(Items[ids[0]].GarmentSummaryOverride))
                return Items[ids[0]].GarmentSummaryOverride;
            List<string> parts=new List<string>();
            HashSet<string> seen=new HashSet<string>();
            foreach(int id in ids) {
                LabelSpec spec=Items[id];
                if(string.IsNullOrEmpty(spec.Placement)) continue;
                string form=ShortFormName(spec.Format);
                foreach(string seg in spec.Placement.Split('／')) {
                    string garment=seg.Trim();
                    int colon=garment.IndexOf('：');
                    if(colon<0) colon=garment.IndexOf(':');
                    if(colon>=0) garment=garment.Substring(0,colon).Trim();
                    if(garment=="") continue;
                    string key=garment+"\0"+form;
                    if(!seen.Add(key)) continue;
                    parts.Add(garment+"："+form);
                }
            }
            return parts.Count<=1?"":string.Join("　",parts);
        }
        /// <summary>Excel「大きさ」欄の短い修飾だけ緑帯に残す（QR／資格／通行服／パート2→パート・帽子 等）。長い説明括弧は落とす。</summary>
        static bool IsExcelSizeQualifier(string inner)
        {
            if(string.IsNullOrEmpty(inner)) return false;
            string[] keys={"QR","資格","通行服","社名","パート2","パート２","パート","実習生2","実習生","社員","QC","管理番号：半分","管理番号","ひらがな","ローマ字","☆","簡易名","1段","2段","苗字","フルネーム","部署","白","赤"};
            for(int i=0;i<keys.Length;i++) if(inner==keys[i]) return true;
            return false;
        }
        public static string ShortFormName(string format)
        {
            if(string.IsNullOrEmpty(format)) return "";
            string s=format.Replace('(','（').Replace(')','）');
            string head=null;
            if(s.StartsWith("小ネーム",StringComparison.Ordinal)) head="小ネーム";
            else if(s.StartsWith("大ネーム",StringComparison.Ordinal)) head="大ネーム";
            if(head!=null) {
                if(s.Length>head.Length && s[head.Length]=='（') {
                    int close=s.IndexOf('）', head.Length+1);
                    if(close>head.Length) {
                        string inner=s.Substring(head.Length+1, close-head.Length-1);
                        if(close==s.Length-1 && IsExcelSizeQualifier(inner)) {
                            if(inner=="パート2" || inner=="パート２") return "パート・帽子";
                            if(inner=="QR") return head+"（QR）";
                            if(inner=="資格") return head+"（資格）";
                            return head+"（"+inner+"）";
                        }
                        if(inner.IndexOf("QR",StringComparison.Ordinal)>=0) return head+"（QR）";
                        if(inner.IndexOf("資格",StringComparison.Ordinal)>=0 || inner.IndexOf("フォーク",StringComparison.Ordinal)>=0) return head+"（資格）";
                        if(inner.IndexOf("パート",StringComparison.Ordinal)>=0 && inner.IndexOf("帽子",StringComparison.Ordinal)>=0) return "パート・帽子";
                        if(inner.IndexOf("通行服",StringComparison.Ordinal)>=0) return head+"（通行服）";
                    }
                }
                return head;
            }
            int paren=s.IndexOf('（');
            return paren>0?s.Substring(0,paren):format;
        }
        public static Size Millimetres(int kind) { return Items[kind].Small?new Size(50,24):new Size(80,50); }
        /// <summary>函館みかど（CompanyCodeName）の番号1欄あたりの最大桁。1～2桁が原則で、少し余裕を持たせる。</summary>
        public const int CompanyCodePartMaxLength=4;
        /// <summary>3欄をハイフン結合したときの最大文字数（4-4-4）。</summary>
        public const int CompanyCodeNumberMaxLength=14;
        public static bool IsHalfWidthDigits(string value) {
            if(string.IsNullOrEmpty(value)) return false;
            for(int i=0;i<value.Length;i++) if(value[i]<'0' || value[i]>'9') return false;
            return true;
        }
        public static string HalfWidthDigits(string value) {
            if(string.IsNullOrEmpty(value)) return "";
            var sb=new System.Text.StringBuilder(value.Length);
            foreach(char c in value) if(c>='0' && c<='9') sb.Append(c);
            return sb.ToString();
        }
        /// <summary>保存文字列を3欄へ分ける。新形式「1-3-6」「0-12-03」。旧5桁「12345」は1・23・45。</summary>
        public static bool TrySplitCompanyCodeNumber(string number, out string first, out string second, out string third) {
            first=second=third="";
            string n=(number??"").Replace('　',' ').Trim();
            if(n.Length==5 && IsHalfWidthDigits(n)) {
                first=n.Substring(0,1); second=n.Substring(1,2); third=n.Substring(3,2);
                return true;
            }
            int h1=n.IndexOf('-');
            if(h1<=0) return false;
            int h2=n.IndexOf('-', h1+1);
            if(h2<0 || n.IndexOf('-', h2+1)>=0) return false;
            first=n.Substring(0,h1);
            second=n.Substring(h1+1, h2-h1-1);
            third=n.Substring(h2+1);
            if(!IsHalfWidthDigits(first) || !IsHalfWidthDigits(second) || !IsHalfWidthDigits(third)) return false;
            if(first.Length>CompanyCodePartMaxLength || second.Length>CompanyCodePartMaxLength || third.Length>CompanyCodePartMaxLength) return false;
            return true;
        }
        public static string JoinCompanyCodeNumber(string first, string second, string third) {
            first=HalfWidthDigits(first); second=HalfWidthDigits(second); third=HalfWidthDigits(third);
            if(first.Length==0 && second.Length==0 && third.Length==0) return "";
            return first+"-"+second+"-"+third;
        }
        /// <summary>印字用。3欄が揃ったときだけ「1-3-6」。揃っていなければ空（余分なハイフンは出さない）。</summary>
        public static string CompanyCodeNumberForPrint(string number) {
            string a,b,c;
            if(!TrySplitCompanyCodeNumber(number, out a, out b, out c)) return "";
            return a+"-"+b+"-"+c;
        }
        public static string Validate(int kind,LabelData d)
        {
            LabelSpec s=Items[kind];
            if(s.Pending!="") return "要確認："+s.Pending;
            if(s.Layout=="Blank") return "無地ラベルです。印字せず、ガイドどおり切り分けて使用してください。";
            if(IsHiddenCustomer(s.Customer)) return "この顧客は選択肢から除外されています。";
            // Unavailable は設定互換用の旧形式。印字対象外だが既存検証では入力なしで通す。
            if(s.Layout=="QR") return LabelRenderer.Validate(3,d);
            if(DepartmentNames(kind)!=null && String.IsNullOrWhiteSpace(d.Header)) return "部署を選択してください。";
            string[] groups=ColorGroups(kind);
            // 色確認専用の Groups は任意。印字に使う区分（サイズ・期生・部署連動色）だけ必須。
            if(s.Layout=="CohortName" && s.CohortColors!=null) {
                int cn; if(!TryCohort(d.Role,out cn) || cn<1) return "期生を数字で入力してください（例：5）。";
                if(string.IsNullOrEmpty(d.CustomColor) && (cn>s.CohortColors.Length || string.IsNullOrEmpty(s.CohortColors[cn-1])))
                    return "この期生の色は未設定です。色指定を確認してください。";
            } else if(groups.Length>0 && ColorGroupAffectsPrint(kind) && Array.IndexOf(groups,SelectedGroup(kind,d))<0 && !IsUnlistedDepartment(kind,d))
                return s.Layout=="CohortName"?"期生を半角数字で入力してください。":(string.IsNullOrEmpty(s.ColorCaption)?"区分":s.ColorCaption)+"を選択してラベルの色を確認してください。";
            if(s.SeparateNameLines) {
                string upperLine, lowerLine;
                GetNamePartLines(s,d,out upperLine,out lowerLine);
                if(String.IsNullOrWhiteSpace(upperLine)) return "上段を入力してください。";
                if(s.KatakanaOnly) {
                    if(!IsKatakanaText(upperLine)) return "カタカナで入力してください（漢字では印字しません）。";
                    if(!String.IsNullOrWhiteSpace(lowerLine) && !IsKatakanaText(lowerLine)) return "カタカナで入力してください（漢字では印字しません）。";
                }
            } else {
                if(s.NeedsName && String.IsNullOrWhiteSpace(d.Person)) return s.Layout=="Surname"?"苗字を入力してください。":"名前を入力してください。";
                if(s.KatakanaOnly && !String.IsNullOrWhiteSpace(d.Person) && !IsKatakanaText(d.Person))
                    return "カタカナで入力してください（漢字では印字しません）。";
            }
            if(s.Layout=="DeptOnly" && String.IsNullOrWhiteSpace(d.Header))return "印字する部署名を入力してください。";
            if(s.Layout=="DeptFurigana" && String.IsNullOrWhiteSpace(d.Role))return "苗字のふりがなをひらがなで入力してください。";
            if(s.Layout=="DeptFurigana" && s.Departments==null && String.IsNullOrWhiteSpace(d.Header))return "部署名を入力してください。";
            if(s.Layout=="RoleName" && s.Reading=="ローマ字" && String.IsNullOrWhiteSpace(d.Role))return "カタカナ氏名を入力してください。";
            if(s.Layout=="StarRoman") {
                int stars;if(!Int32.TryParse(d.Role,out stars)||stars<0||stars>99)return "☆の数を0～99で入力してください。";
                if(String.IsNullOrWhiteSpace(d.Header))return "苗字のローマ字を入力してください。";
            }
            if(s.Layout=="SplitCode" && !System.Text.RegularExpressions.Regex.IsMatch(d.Person.Trim(),@"^[A-Za-z]-[0-9]+$"))return "記号と番号を半角で入力してください（例：M-23）。";
            if(s.Layout=="MixedName" && !HasEmphasis(d)) return "名前の大きくする部分を選択し、「選択部分を大きく」を押してください。";
            if(s.Layout=="CompanyCodeName") {
                if(String.IsNullOrWhiteSpace(d.Number)) return "番号を入力してください。";
                string part1, part2, part3;
                if(!TrySplitCompanyCodeNumber(d.Number, out part1, out part2, out part3))
                    return "番号は3欄すべて半角数字で入力してください。";
            } else if(s.NeedsNumber && !(s.NameOnlyOption && d.NameOnly) && !(s.OptionalNumber && String.IsNullOrWhiteSpace(d.Number))) {
                if(String.IsNullOrWhiteSpace(d.Number)) return "管理番号を入力してください。";
                foreach(char c in d.Number) if(c<'0'||c>'9') return "管理番号は半角数字で入力してください。";
                if(s.NumberLength>0 && d.Number.Length!=s.NumberLength) return "番号は半角数字"+s.NumberLength+"桁で入力してください。";
            }
            int numeric;
            if(s.Layout=="PrefixName" && (!Int32.TryParse(d.Number,out numeric) || numeric<1 || numeric>50)) return "丸数字の番号は1～50で入力してください。";
            if(s.Layout=="CohortName" && (!TryCohort(d.Role,out numeric) || numeric<1 || numeric>999)) return "期生は1～999で入力してください。";
            if(s.Layout=="DeptNumberName" && String.IsNullOrWhiteSpace(d.Header)) return "部署を入力してください。";
            if(s.Layout=="SizeNumber" && d.ColorDepartment.StartsWith("その他") && !System.Text.RegularExpressions.Regex.IsMatch(d.Header,@"^[3-9]\d*L$|^[12]\d+L$")) return "サイズを半角で入力してください（例：10L）。";
            if((s.Layout=="InitialName" || s.Layout=="InitialMixed") && d.Role.Replace('　',' ').Trim().Length>1) return "追加する名前は1文字で入力してください。";
            if(s.Layout=="NameParts" && !s.SeparateNameLines && d.Person.Replace('　',' ').Trim().IndexOf(' ')<0) return "苗字と名前の間に半角スペースを入れてください。";
            if(s.StrictFont) {
                float fixedPt=PickFont(s.MaximumFont,d.PersonFontSet,d.PersonFontPt);
                using(Bitmap b=new Bitmap(1,1)) using(Graphics g=Graphics.FromImage(b)) {
                    string text=NameForPrint(s,d.Person); Size mm=Millimetres(kind);
                    RectangleF area=s.Layout=="DeptName"?Mm(1,9,48,14):Mm(1,1,mm.Width-2,mm.Height-2);
                    if(Fit(g,text,s.Family,area,fixedPt)<fixedPt) return "固定"+fixedPt+"ptでは名前が枠に収まりません。表記を確認して短くしてください。";
                }
            }
            return null;
        }
        /// <summary>ユーザー明示ptを優先。未設定・範囲外・非数は catalog 側の値を維持。</summary>
        public static float PickFont(float catalog,bool userSet,float userPt) {
            if(!userSet) return catalog;
            if(float.IsNaN(userPt) || float.IsInfinity(userPt) || userPt<6f || userPt>120f) return catalog;
            return userPt;
        }
        public static float DefaultHeadingPt(LabelSpec s) {
            if(s.DefaultHeadingPtOverride>0) return s.DefaultHeadingPtOverride;
            if(s.HeadingFont>0) return s.HeadingFont;
            if(s.Layout=="HeadingName") return 12;
            if(s.Layout=="NumberName" || s.Layout=="CompanyCodeName" || s.Layout=="CohortName") return 18;
            return s.Small?18:26;
        }
        public static float DefaultLowerNamePt(LabelSpec s,LabelData d) {
            string upper, lower;
            GetNamePartLines(s,d,out upper,out lower);
            return GenericSize(s.Small, lower);
        }
        public static float DefaultPersonPt(LabelSpec s,LabelData d) {
            string name=NameForPrint(s,d.Person);
            if(s.SeparateNameLines) {
                string upper, lower;
                GetNamePartLines(s,d,out upper,out lower);
                name=NameForPrint(s,upper);
            }
            if(s.Layout=="InitialMixed") return String.IsNullOrWhiteSpace(d.Role)?104:80;
            // GOOD NEWS 大など：2文字80／3文字64／4文字以降は MaximumFont(上限)へフィット
            if(s.SurnameSizing) {
                if(!String.IsNullOrWhiteSpace(d.Role) && s.Layout!="Surname" && !s.SurnameOnly) return 56;
                int n=name.Replace(" ","").Replace("　","").Length;
                if(n<=2) return 80;
                if(n==3) return 64;
                return s.MaximumFont>0?s.MaximumFont:48;
            }
            if(s.MaximumFont>0) return s.MaximumFont;
            if(s.Layout=="Surname" && !s.SurnameOnly) return 36;
            if(s.Layout=="StarRoman") return 50;
            if(s.Layout=="MixedName") return 42;
            if(s.Layout=="SplitNumber" || s.Layout=="NumberOnly" || s.Layout=="SizeNumber") {
                if(s.MaximumFont>0) return s.MaximumFont;
                return GenericSize(s.Small,s.Layout=="NumberOnly"?d.Number:s.Layout=="SizeNumber"?((d.ColorDepartment.StartsWith("その他")?d.Header:d.ColorDepartment)+" "+d.Number):name);
            }
            return GenericSize(s.Small,name);
        }
        public static float DefaultRolePt(LabelSpec s) {
            if(s.DefaultRolePtOverride>0) return s.DefaultRolePtOverride;
            if(s.Layout=="DeptFurigana") return 28;
            if(s.Layout=="DeptRoleName") return 24;
            if(s.Layout=="StarRoman") return 26;
            if(s.Layout=="InitialMixed") return 54;
            if(s.Layout=="RoleName") return DefaultHeadingPt(s);
            if(s.Layout=="QR" || s.Layout=="Legacy") return 22;
            return DefaultHeadingPt(s);
        }
        public static float DefaultNumberPt(LabelSpec s,LabelData d) {
            if(s.Layout=="SplitNumber") return s.MaximumFont>0?s.MaximumFont:36;
            if(s.Layout=="NumberOnly" || s.Layout=="SizeNumber") return DefaultPersonPt(s,d);
            if(s.Layout=="NumberName" || s.Layout=="CompanyCodeName" || s.Layout=="HeadingName") return DefaultHeadingPt(s);
            if(s.Layout=="DeptNumberName") return DefaultHeadingPt(s);
            if(s.Layout=="Legacy" || s.Layout=="QR") return s.Small?8:10;
            return DefaultHeadingPt(s);
        }
        public static float DefaultHeaderPt(LabelSpec s,LabelData d) {
            if(s.Layout=="DeptOnly") {
                string dept=(d.Header??"").Replace('　',' ');
                return s.MaximumFont>0?s.MaximumFont:GenericSize(s.Small,dept);
            }
            if(s.Layout=="StarRoman") return 26;
            if(s.Layout=="Legacy" || s.Layout=="QR") return s.Small?16:26;
            return DefaultHeadingPt(s);
        }
        public static string NameForPrint(LabelSpec s,string value)
        {
            string name=value.Replace('　',' ').Trim();
            if(s.Layout=="Surname" || s.SurnameOnly) { int space=name.IndexOf(' '); if(space>=0) name=name.Substring(0,space); }
            if(s.SpaceSurname && name.Length==2) name=name.Substring(0,1)+" "+name.Substring(1,1);
            if(s.Reading=="半角カタカナ")name=ToHalfWidthKana(name);
            return name;
        }
        static readonly Dictionary<string,string> HalfWidthKana=CreateKanaMap();
        static Dictionary<string,string> CreateKanaMap(){var map=new Dictionary<string,string>();for(int c=0xFF61;c<=0xFF9F;c++){string half=Char.ConvertFromUtf32(c);map[half.Normalize(System.Text.NormalizationForm.FormKC)]=half;foreach(int mark in new[]{0xFF9E,0xFF9F}){string pair=half+Char.ConvertFromUtf32(mark);string full=pair.Normalize(System.Text.NormalizationForm.FormKC);if(full.Length==1)map[full]=pair;}}return map;}
        public static string ToHalfWidthKana(string value){var result=new System.Text.StringBuilder();foreach(char c in value.Normalize(System.Text.NormalizationForm.FormKC)){string converted;result.Append(HalfWidthKana.TryGetValue(c.ToString(),out converted)?converted:c.ToString());}return result.ToString();}
        public static string Circled(int n) { return n>=1 && n<=20?Char.ConvertFromUtf32(0x2460+n-1):n<=35 && n>=21?Char.ConvertFromUtf32(0x3251+n-21):n<=50 && n>=36?Char.ConvertFromUtf32(0x32B1+n-36):"("+n+")"; }
        public static bool HasEmphasis(LabelData d) {
            return d.EmphasisStart>=0 && d.EmphasisLength>0 && d.EmphasisStart<=d.Person.Length-d.EmphasisLength && !String.IsNullOrWhiteSpace(d.Person.Substring(d.EmphasisStart,d.EmphasisLength));
        }
        // Measure and draw the exact same runs; shrink all runs by the same factor.
        public static void MixedLine(Graphics g,LabelData d,string family,RectangleF area) { MixedLine(g,d,family,area,24,42); }
        public static void MixedLine(Graphics g,LabelData d,string family,RectangleF area,float normal,float emphasized) {
            string name=d.Person.Replace('　',' ');
            bool selected=HasEmphasis(d);
            string[] runs=selected?new string[]{name.Substring(0,d.EmphasisStart),name.Substring(d.EmphasisStart,d.EmphasisLength),name.Substring(d.EmphasisStart+d.EmphasisLength)}:new string[]{name,"",""};
            float[] points={normal,emphasized,normal};
            using(StringFormat format=new StringFormat(StringFormat.GenericTypographic)) {
                format.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.MeasureTrailingSpaces;
                float width=0,height=0,ascent=0;
                for(int i=0;i<3;i++) if(runs[i].Length>0) using(Font f=new Font(family,points[i]*100f/72f,StyleFor(family),GraphicsUnit.Pixel)) {
                    width+=g.MeasureString(runs[i],f,new PointF(),format).Width;
                    height=Math.Max(height,f.GetHeight(g));
                    ascent=Math.Max(ascent,f.Size*f.FontFamily.GetCellAscent(StyleFor(family))/f.FontFamily.GetEmHeight(StyleFor(family)));
                }
                if(width==0 || height==0) return;
                float scale=Math.Min(1,Math.Min(area.Width/width,area.Height/height));
                float x=area.Left+(area.Width-width*scale)/2, baseline=area.Top+(area.Height-height*scale)/2+ascent*scale;
                for(int i=0;i<3;i++) if(runs[i].Length>0) using(Font f=new Font(family,points[i]*scale*100f/72f,StyleFor(family),GraphicsUnit.Pixel)) {
                    float a=f.Size*f.FontFamily.GetCellAscent(StyleFor(family))/f.FontFamily.GetEmHeight(StyleFor(family));
                    g.DrawString(runs[i],f,Brushes.Black,new PointF(x,baseline-a),format);
                    x+=g.MeasureString(runs[i],f,new PointF(),format).Width;
                }
            }
        }
        // Fit against both width and height, in 1/100-inch drawing units.
        public static float Fit(Graphics g,string text,string family,RectangleF area,float maximum)
        {
            return Fit(g,text,family,StyleFor(family),area,maximum);
        }
        public static float Fit(Graphics g,string text,string family,FontStyle style,RectangleF area,float maximum)
        {
            using(StringFormat format=new StringFormat(StringFormat.GenericTypographic)) {
                format.FormatFlags|=StringFormatFlags.NoWrap;
                using(Font maximumFont=new Font(family,maximum*100f/72f,style,GraphicsUnit.Pixel)) {
                    SizeF maximumSize=g.MeasureString(text.Length==0?"国":text,maximumFont,new PointF(0,0),format);
                    if(maximumSize.Width<=area.Width && maximumSize.Height<=area.Height) return maximum;
                }
                float low=1,high=maximum;
                for(int n=0;n<20;n++) {
                    float p=(low+high)/2;
                    using(Font f=new Font(family,p*100f/72f,style,GraphicsUnit.Pixel)) {
                        SizeF measured=g.MeasureString(text.Length==0?"国":text,f,new PointF(0,0),format);
                        if(measured.Width<=area.Width && measured.Height<=area.Height) low=p; else high=p;
                    }
                }
                return (float)Math.Floor(low*4)/4;
            }
        }
        static RectangleF Mm(float x,float y,float w,float h) { return new RectangleF(x/0.254f,y/0.254f,w/0.254f,h/0.254f); }
        // Large 2-row (上下2段) — match ★★ネーム作成管理用.xls「大汎用２段」系:
        // tape width 50mm split into two equal columns (≈25mm each), text rotation -90° (BIFF 180).
        // After mapping columns → app Y bands: upper center 12.5mm, lower center 37.5mm.
        // Per-format 段サイズは LabelSpec.UpperBandMm / LowerBandMm（仕分けExcel）。
        const float LargeTwoRowUpperYMm=0f, LargeTwoRowUpperHeightMm=25f;
        const float LargeTwoRowLowerYMm=25f, LargeTwoRowLowerHeightMm=25f;
        static void TwoRowBands(LabelSpec s,Size mm,out RectangleF upper,out RectangleF lower) {
            if(s.UpperBandMm>0f && s.LowerBandMm>0f) {
                upper=Mm(1,0,mm.Width-2,s.UpperBandMm);
                lower=Mm(1,s.UpperBandMm,mm.Width-2,s.LowerBandMm);
                return;
            }
            if(s.Small) { upper=Mm(1,2,mm.Width-2,7); lower=Mm(1,9,mm.Width-2,14); }
            else { upper=Mm(1,LargeTwoRowUpperYMm,mm.Width-2,LargeTwoRowUpperHeightMm); lower=Mm(1,LargeTwoRowLowerYMm,mm.Width-2,LargeTwoRowLowerHeightMm); }
        }
        public static void Line(Graphics g,string text,string family,RectangleF area,float maximum)
        { Line(g,text,family,area,maximum,false,StringAlignment.Center); }
        public static void Line(Graphics g,string text,string family,RectangleF area,float maximum,bool strict)
        { Line(g,text,family,area,maximum,strict,StringAlignment.Center); }
        public static void Line(Graphics g,string text,string family,RectangleF area,float maximum,bool strict,StringAlignment align)
        { Line(g,text,family,area,maximum,strict,align,StringAlignment.Center); }
        public static void Line(Graphics g,string text,string family,RectangleF area,float maximum,bool strict,StringAlignment align,StringAlignment lineAlign)
        {
            Line(g,text,family,StyleFor(family),area,maximum,strict,align,lineAlign);
        }
        public static void Line(Graphics g,string text,string family,FontStyle style,RectangleF area,float maximum)
        {
            Line(g,text,family,style,area,maximum,false,StringAlignment.Center,StringAlignment.Center);
        }
        public static void Line(Graphics g,string text,string family,FontStyle style,RectangleF area,float maximum,bool strict,StringAlignment align,StringAlignment lineAlign)
        {
            if(String.IsNullOrWhiteSpace(text)) return;
            float size=strict?maximum:Fit(g,text,family,style,area,maximum);
            using(Font f=new Font(family,size*100f/72f,style,GraphicsUnit.Pixel))
            using(StringFormat format=new StringFormat(StringFormat.GenericTypographic)) {
                format.FormatFlags|=StringFormatFlags.NoWrap;
                format.Alignment=align; format.LineAlignment=lineAlign;
                g.DrawString(text,f,Brushes.Black,area,format);
            }
        }
        /// <summary>小ネーム左右分割の印字領域（既存 SplitNumber / SplitCode と同一）。左 Mm(1,1,23,22)・右 Mm(26,1,23,22)。</summary>
        public static void SplitNumberAreas(out RectangleF left, out RectangleF right)
        {
            left=Mm(1,1,23,22);
            right=Mm(26,1,23,22);
        }
        /// <summary>同じ番号／記号を左右に印字。顧客 SplitNumber・SplitCode は StyleFor のまま（見た目変更なし）。</summary>
        public static void DrawSplitSides(Graphics g, string text, string family, float maximumPt)
        {
            DrawSplitSides(g, text, family, maximumPt, StyleFor(family));
        }
        /// <summary>左右分割印字。汎用「左右番号」は Bold 指定で呼ぶ。</summary>
        public static void DrawSplitSides(Graphics g, string text, string family, float maximumPt, FontStyle style)
        {
            RectangleF left, right;
            SplitNumberAreas(out left, out right);
            Line(g, text, family, style, left, maximumPt);
            Line(g, text, family, style, right, maximumPt);
        }
        static RectangleF Nudge(RectangleF area,float mm) {
            if(mm<=0) return area;
            float dx=mm/0.254f;
            area.X+=dx; area.Width=Math.Max(1,area.Width-dx); return area;
        }
        public static void Draw(Graphics g,int kind,LabelData d)
        {
            LabelSpec s=Items[kind]; Size mm=Millimetres(kind); string name=NameForPrint(s,d.Person);
            if(s.Pending!="") { Line(g,"仕様確認中",P,Mm(1,1,mm.Width-2,mm.Height-2),16); return; }
            if(s.Layout=="Blank") return;
            // Umios十勝 Layout=QR → kind=3 描画（札幌と同経路：数字X維持・QR横中央＝数字横中央）。部署・役職・氏名は kind=3 既存のまま。
            if(s.Layout=="QR") { LabelRenderer.Draw(g,3,d); return; }
            if(s.Layout=="MixedName") {
                float emph=PickFont(42,d.PersonFontSet,d.PersonFontPt);
                float normal=PickFont(24,d.PersonFontSet,d.PersonFontSet?d.PersonFontPt*24f/42f:24);
                MixedLine(g,d,s.Family,Mm(1,1,78,48),normal,emph); return;
            }
            if(s.Layout=="FixedSingle") { Line(g,s.Heading,s.Family,Mm(1,1,mm.Width-2,mm.Height-2),s.MaximumFont); return; }
            if(s.Layout=="Fixed") {
                string[] lines=s.Heading.Split('\n');
                RectangleF fu, fl; TwoRowBands(s,mm,out fu,out fl);
                Line(g,lines[0],s.Family,fu,30,false,StringAlignment.Center,s.UpperLineAlign);
                Line(g,lines[1],s.Family,fl,28,false,StringAlignment.Center,s.LowerLineAlign); return;
            }
            float maximum=s.MaximumFont>0?s.MaximumFont:(s.Layout=="Surname" && !s.SurnameOnly?36:GenericSize(s.Small,name));
            if(s.SurnameSizing) {
                int sn=name.Replace(" ","").Replace("　","").Length;
                maximum=sn<=2?80:sn==3?64:(s.MaximumFont>0?s.MaximumFont:48);
            }
            maximum=PickFont(maximum,d.PersonFontSet,d.PersonFontPt);
            float heading=PickFont(s.HeadingFont>0?s.HeadingFont:(s.Small?18:26),d.HeaderFontSet,d.HeaderFontPt);
            float rolePt=PickFont(DefaultRolePt(s),d.RoleFontSet,d.RoleFontPt);
            float numberPt=PickFont(DefaultNumberPt(s,d),d.NumberFontSet,d.NumberFontPt);
            StringAlignment upperAlign=s.IndentUpper?StringAlignment.Near:StringAlignment.Center;
            FontStyle bodyStyle=StyleFor(s);
            FontStyle headerStyle=StyleForHeader(s);
            RectangleF upper, lower; TwoRowBands(s,mm,out upper,out lower);
            if(s.Layout=="DeptOnly"){
                string dept=d.Header.Replace('　',' ');
                float deptMax=s.MaximumFont>0?s.MaximumFont:GenericSize(s.Small,dept);
                Line(g,dept,s.Family,bodyStyle,Mm(1,1,mm.Width-2,mm.Height-2),PickFont(deptMax,d.HeaderFontSet,d.HeaderFontPt));return;
            }
            if(s.Layout=="DeptRoleName") {
                Line(g,d.Header,s.Family,Mm(1,3,78,10),heading,false,upperAlign);
                Line(g,d.Role,s.Family,Nudge(Mm(1,15,78,10),s.MiddleNudge),rolePt,false,s.MiddleNudge>0?StringAlignment.Near:StringAlignment.Center);
                Line(g,name,s.Family,Mm(1,27,78,22),maximum);return;
            }
            if(s.Layout=="DeptFurigana") {
                string top=DeptWithTitle(d);
                string furi=s.SpaceFurigana?SpaceFuriganaText(d.Role):d.Role.Replace('　',' ');
                float uh=s.UpperBandMm>0?s.UpperBandMm:12.8f;
                float mh=s.MiddleBandMm>0?s.MiddleBandMm:12.5f;
                float lh=s.LowerBandMm>0?s.LowerBandMm:24.7f;
                // 帯未指定の既存形式は従来座標を維持
                if(s.UpperBandMm<=0 && s.MiddleBandMm<=0 && s.LowerBandMm<=0) {
                    Line(g,top,s.Family,Mm(1,2,78,10),heading,false,upperAlign);
                    Line(g,furi,s.Family,Mm(1,14,78,10),rolePt);
                    Line(g,name,s.Family,Mm(1,25,78,24),maximum);return;
                }
                RectangleF bu=Mm(1,0,mm.Width-2,uh);
                RectangleF bm=Mm(1,uh,mm.Width-2,mh);
                RectangleF bl=Mm(1,uh+mh,mm.Width-2,lh);
                Line(g,top,s.Family,headerStyle,bu,heading,false,upperAlign,s.UpperLineAlign);
                Line(g,furi,s.Family,bodyStyle,bm,rolePt,false,s.MiddleAlign,s.MiddleLineAlign);
                Line(g,name,s.Family,bodyStyle,bl,maximum,false,s.LowerAlign,s.LowerLineAlign);return;
            }
            if(s.Layout=="StarRoman") {
                int stars;if(!Int32.TryParse(d.Role,out stars))stars=0;stars=Math.Max(0,Math.Min(99,stars));
                if(stars>0)Line(g,new string('☆',stars),s.Family,Mm(1,2,78,10),rolePt);
                Line(g,name,s.Family,Mm(1,stars>0?13:3,78,stars>0?22:30),maximum);
                Line(g,d.Header,s.Family,Mm(1,36,78,12),PickFont(26,d.HeaderFontSet,d.HeaderFontPt));return;
            }
            if(s.Layout=="OptionalHeading" && !String.IsNullOrWhiteSpace(d.Header)){
                Line(g,d.Header,s.Family,upper,heading,false,upperAlign,s.UpperLineAlign);
                Line(g,name,s.Family,bodyStyle,lower,maximum,false,StringAlignment.Center,s.LowerLineAlign);return;
            }
            if(s.Layout=="SplitCode") { DrawSplitSides(g,name,s.Family,maximum,bodyStyle); return; }
            if(s.Layout=="DeptName" || s.Layout=="DeptNumberName") {
                if(s.Layout=="DeptNumberName") {
                    float uy, uh;
                    if(s.UpperBandMm>0f) { uy=0f; uh=s.UpperBandMm; }
                    else if(s.Small) { uy=2f; uh=7f; }
                    else { uy=LargeTwoRowUpperYMm; uh=LargeTwoRowUpperHeightMm; }
                    Line(g,d.Header.Replace('　',' '),s.Family,Mm(1,uy,(mm.Width-3)/2f,uh),heading,false,upperAlign,s.UpperLineAlign);
                    Line(g,d.Number,s.Family,Mm(mm.Width/2f+0.5f,uy,(mm.Width-3)/2f,uh),numberPt,false,upperAlign,s.UpperLineAlign);
                } else {
                    string deptLine=s.Titles!=null?DeptWithTitle(d):d.Header.Replace('　',' ');
                    Line(g,deptLine,s.Family,upper,heading,false,upperAlign,s.UpperLineAlign);
                }
                Line(g,name,s.Family,bodyStyle,lower,maximum,s.StrictFont,StringAlignment.Center,s.LowerLineAlign); return;
            }
            if(s.Layout=="RoleName") {
                if(!String.IsNullOrWhiteSpace(d.Role)) {
                    Line(g,d.Role,s.Family,bodyStyle,upper,rolePt,false,upperAlign,s.UpperLineAlign);
                    Line(g,name,s.Family,bodyStyle,lower,maximum,false,StringAlignment.Center,s.LowerLineAlign);
                } else Line(g,name,s.Family,bodyStyle,Mm(1,1,mm.Width-2,mm.Height-2),maximum);
                return;
            }
            if(s.Layout=="RepeatName" || s.Layout=="NameParts") {
                string first=name,second=name;
                if(s.Layout=="NameParts") GetNamePartLines(s,d,out first,out second);
                float firstPt=s.Layout=="RepeatName"?maximum:PickFont(GenericSize(s.Small,first),d.PersonFontSet,d.PersonFontPt);
                bool lowerFont=s.SeparateNameLines && d.LowerNameFontSet;
                float secondPt=s.Layout=="RepeatName"?maximum:PickFont(GenericSize(s.Small,second),lowerFont||d.PersonFontSet,lowerFont?d.LowerNameFontPt:d.PersonFontPt);
                if(s.SeparateNameLines && String.IsNullOrWhiteSpace(second)) {
                    Line(g,first,s.Family,Mm(1,1,mm.Width-2,mm.Height-2),firstPt,false,StringAlignment.Center,StringAlignment.Center);
                    return;
                }
                if(s.UpperBandMm>0f && s.LowerBandMm>0f) {
                    Line(g,first,s.Family,upper,firstPt,false,StringAlignment.Center,s.UpperLineAlign);
                    Line(g,second,s.Family,lower,secondPt,false,StringAlignment.Center,s.LowerLineAlign);
                } else if(s.Small) {
                    float height=(mm.Height-4)/2f;
                    Line(g,first,s.Family,Mm(1,2,mm.Width-2,height),firstPt);
                    Line(g,second,s.Family,Mm(1,mm.Height/2f+1,mm.Width-2,height),secondPt);
                } else {
                    Line(g,first,s.Family,Mm(1,LargeTwoRowUpperYMm,mm.Width-2,LargeTwoRowUpperHeightMm),firstPt);
                    Line(g,second,s.Family,Mm(1,LargeTwoRowLowerYMm,mm.Width-2,LargeTwoRowLowerHeightMm),secondPt);
                }
                return;
            }
            if(s.Layout=="InitialName" && !String.IsNullOrWhiteSpace(d.Role)) name+="("+d.Role.Trim()+")";
            if(s.Layout=="InitialMixed") {
                if(String.IsNullOrWhiteSpace(d.Role)) Line(g,name,s.Family,Mm(1,1,mm.Width-2,mm.Height-2),PickFont(104,d.PersonFontSet,d.PersonFontPt));
                else MixedLine(g,new LabelData {Person=name+d.Role.Trim(),EmphasisStart=name.Length,EmphasisLength=d.Role.Trim().Length},s.Family,Mm(1,1,mm.Width-2,mm.Height-2),
                    PickFont(80,d.PersonFontSet,d.PersonFontPt),PickFont(54,d.RoleFontSet,d.RoleFontPt));
                return;
            }
            if(s.Layout=="NumberOnly") name=d.Number;
            if(s.Layout=="SizeNumber") name=(d.ColorDepartment.StartsWith("その他")?d.Header:d.ColorDepartment)+" "+d.Number;
            int value;
            if(s.Layout=="PrefixName") name=(Int32.TryParse(d.Number,out value)?Circled(value):d.Number)+(s.Reading=="半角カタカナ"?" ":"")+name;
            // 番号任意の形式（弁釜）で番号が空なら「社員番号：」行を出さず、本文だけを1段で印字
            // 「名前のみ」（弁釜函館）：丸数字・社員番号を付けず、氏名だけを1段・中央で印字
            bool nameOnly=s.NameOnlyOption && d.NameOnly;
            bool noNumberLine=nameOnly || (s.OptionalNumber && String.IsNullOrWhiteSpace(d.Number) && (s.Layout=="NumberName" || s.Layout=="CohortName"));
            if(s.Layout=="CohortName" && !nameOnly) name=(TryCohort(d.Role,out value)?Circled(value):d.Role)+" "+name;
            if(s.Layout=="HeadingName" || (s.Layout=="NumberName" && !noNumberLine) || (s.Layout=="CohortName" && !noNumberLine) || s.Layout=="CompanyCodeName") {
                string top=s.Layout=="HeadingName"?s.Heading:s.NumberPrefix+d.Number;
                if(s.Layout=="CompanyCodeName") {
                    string code=CompanyCodeNumberForPrint(d.Number);
                    top=code.Length==0?s.Heading:s.Heading+" "+code;
                }
                float topPt=s.HeadingFont>0?s.HeadingFont:s.Layout=="HeadingName"?12:18;
                if(s.Layout=="HeadingName") topPt=PickFont(topPt,d.HeaderFontSet,d.HeaderFontPt);
                if(s.Layout=="NumberName" || s.Layout=="CompanyCodeName") topPt=PickFont(topPt,d.NumberFontSet,d.NumberFontPt);
                string topFamily=s.HeaderFamily!=""?s.HeaderFamily:s.Family;
                Line(g,top,topFamily,StyleFor(topFamily),upper,topPt,false,upperAlign,s.UpperLineAlign);
                Line(g,name,s.Family,bodyStyle,lower,maximum,s.StrictFont,StringAlignment.Center,s.LowerLineAlign);
            } else if(s.Layout=="SplitNumber") {
                DrawSplitSides(g,d.Number,s.Family,numberPt,bodyStyle);
            } else if(s.Layout=="NumberOnly" || s.Layout=="SizeNumber") {
                Line(g,name,s.Family,bodyStyle,Mm(1,1,mm.Width-2,mm.Height-2),numberPt);
            } else {
                Line(g,name,s.Family,bodyStyle,Mm(1,1,mm.Width-2,mm.Height-2),maximum,s.StrictFont,s.IndentUpper && s.Layout=="Surname"?StringAlignment.Near:StringAlignment.Center,StringAlignment.Center);
            }
        }
        public static float GenericSize(bool small,string name) {
            int n=name.Replace(" ","").Replace("　","").Length;
            return small?(n<=4?26:n==5?24:20):(n<=4?48:n==5?38:30);
        }
    }
}
