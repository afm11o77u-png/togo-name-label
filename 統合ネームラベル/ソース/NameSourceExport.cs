using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace UnifiedLabels
{
    /// <summary>
    /// 今のラベル定義（LabelCatalog.Items と顧客一覧）を、指示書デスクの「ネーム情報（ソース）」に
    /// 取り込める JSON に書き出す。書き出すだけで、ラベルの表示・印刷は何も変えない。
    /// 形式は ../ネーム情報spec仕様.md を参照。外部 DLL は使わない（手書きの JSON 出力）。
    /// </summary>
    static class NameSourceExport
    {
        public const int SchemaVersion = 1;
        public const int SpecVersion = 1;

        // ===== 画面から呼ぶ入口 =====
        public static void Run(IWin32Window owner)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "ネーム情報へ書き出し";
                dlg.Filter = "JSON ファイル (*.json)|*.json|すべてのファイル (*.*)|*.*";
                dlg.DefaultExt = "json";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.FileName = "ネーム情報書き出し_" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".json";
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    int rows, notes;
                    string json = BuildJson(out rows, out notes);
                    File.WriteAllText(dlg.FileName, json, new UTF8Encoding(false));
                    MessageBox.Show(owner,
                        "書き出しました。\r\n\r\n形式の行: " + rows + " 件\r\n補足の行: " + notes + " 件\r\n\r\n" + dlg.FileName +
                        "\r\n\r\nこのファイルには顧客名が入っています。指示書デスクへの取り込み以外には使わず、GitHub などには置かないでください。",
                        "ネーム情報へ書き出し", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, "書き出せませんでした。\r\n" + ex.Message, "ネーム情報へ書き出し", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        // ===== JSON 全体 =====
        public static string BuildJson(out int rowCount, out int noteCount)
        {
            rowCount = 0; noteCount = 0;
            var root = new JObject();
            root.Add("schemaVersion", SchemaVersion);
            root.Add("exportedAt", DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture));
            root.Add("app", "togo-name-label");
            root.Add("appVersion", AutoUpdater.CurrentLabel);
            var rows = new List<object>();
            for (int kind = 0; kind < LabelCatalog.Items.Length; kind++)
            {
                LabelSpec s = LabelCatalog.Items[kind];
                rows.Add(Row(kind, s)); rowCount++;
                string customer = CustomerName(s.Customer);
                string[] departments = SafeDepartments(kind);
                if (departments != null && departments.Length > 0)
                {
                    rows.Add(NoteRow(customer, s, "部署: " + string.Join("、", NonEmpty(departments)))); noteCount++;
                }
                if (s.Titles != null && s.Titles.Length > 0)
                {
                    rows.Add(NoteRow(customer, s, "役職: " + string.Join("、", NonEmpty(s.Titles)))); noteCount++;
                }
            }
            root.Add("rows", rows);
            var sb = new StringBuilder();
            Json.Write(sb, root, 0);
            sb.Append("\r\n");
            return sb.ToString();
        }

        static IEnumerable<string> NonEmpty(string[] values)
        {
            foreach (string v in values) if (!string.IsNullOrEmpty(v)) yield return v;
        }

        static string CustomerName(int customer)
        {
            return customer >= 0 && customer < LabelCatalog.Customers.Length ? LabelCatalog.Customers[customer] : "";
        }

        static string[] SafeDepartments(int kind)
        {
            try { return LabelCatalog.DepartmentNames(kind); } catch { return null; }
        }

        static JObject EmptyRow(string kindName)
        {
            var r = new JObject();
            r.Add("kind", kindName);
            foreach (string key in new[] { "customer", "placement", "size", "color", "font", "font_size", "bold", "lines", "name_rule", "fixed_text", "band", "note", "memo", "assignee", "name_id", "form_name", "dims" })
                r.Add(key, "");
            return r;
        }

        static JObject NoteRow(string customer, LabelSpec s, string text)
        {
            var r = EmptyRow("note");
            r.Set("customer", customer);
            r.Set("form_name", s.Format ?? "");
            r.Set("note", text);
            r.Add("spec", new JObject());
            return r;
        }

        // ===== 1形式＝1行 =====
        static JObject Row(int kind, LabelSpec s)
        {
            var r = EmptyRow("row");
            Size mm = LabelCatalog.Millimetres(kind);
            r.Set("customer", CustomerName(s.Customer));
            r.Set("placement", s.Placement ?? "");
            r.Set("size", s.UnknownSize ? "不明" : s.Small ? "小" : "大");
            r.Set("color", ColorText(kind, s));
            r.Set("font", FontText(s));
            r.Set("font_size", FontSizeText(s));
            r.Set("bold", BoldText(s));
            r.Set("lines", LinesText(s));
            r.Set("name_rule", NameRuleText(kind, s));
            r.Set("fixed_text", (s.Heading ?? "").Replace("\n", " / "));
            r.Set("band", BandText(s));
            r.Set("note", NoteText(s));
            r.Set("form_name", s.Format ?? "");
            r.Set("dims", mm.Width + "×" + mm.Height);
            r.Add("spec", Spec(kind, s));
            return r;
        }

        // ===== 人が読む列 =====
        static string ColorText(int kind, LabelSpec s)
        {
            if (s.ManualLabelColor) return "手動で選ぶ（" + string.Join("・", LabelCatalog.ManualLabelColors) + "）";
            if (s.CohortColors != null)
            {
                var parts = new List<string>();
                for (int i = 0; i < s.CohortColors.Length; i++) if (!string.IsNullOrEmpty(s.CohortColors[i])) parts.Add((i + 1) + "期=" + s.CohortColors[i]);
                return "期生で決まる（" + string.Join("、", parts) + "）";
            }
            if (s.FixedColor != "") return s.FixedColor;
            if (s.Groups.Length > 0)
            {
                var parts = new List<string>();
                for (int i = 0; i < s.Groups.Length; i++) parts.Add(s.Groups[i] + "=" + (i < s.Colors.Length ? s.Colors[i] : ""));
                return (s.ColorCaption != "" ? s.ColorCaption : "区分") + "で決まる（" + string.Join("、", parts) + "）";
            }
            string d = DefaultColor(kind);
            return d;
        }

        static string DefaultColor(int kind)
        {
            try { return LabelCatalog.ColorName(kind, new LabelData()); } catch { return ""; }
        }

        static string FontText(LabelSpec s)
        {
            if (s.HeaderFamily != "" && s.HeaderFamily != s.Family) return "上段: " + s.HeaderFamily + " / 本文: " + s.Family;
            return s.Family ?? "";
        }

        static string FontSizeText(LabelSpec s)
        {
            var parts = new List<string>();
            if (s.HeadingFont > 0) parts.Add("上段 " + Num(s.HeadingFont) + "pt");
            if (s.SurnameSizing) parts.Add("氏名 2文字80pt・3文字64pt・4文字以上" + Num(s.MaximumFont > 0 ? s.MaximumFont : 48) + "pt");
            else if (s.MaximumFont > 0) parts.Add("氏名 " + Num(s.MaximumFont) + "pt" + (s.StrictFont ? "固定（縮小しない）" : "上限"));
            if (parts.Count == 0) return "自動（文字数で決まる）";
            return string.Join("、", parts);
        }

        static string BoldText(LabelSpec s)
        {
            bool body = LabelCatalog.StyleFor(s) == FontStyle.Bold;
            bool head = LabelCatalog.StyleForHeader(s) == FontStyle.Bold;
            if (body == head) return body ? "太字" : "標準";
            return "上段: " + (head ? "太字" : "標準") + " / 本文: " + (body ? "太字" : "標準");
        }

        static string LinesText(LabelSpec s)
        {
            string d;
            return LayoutNames.TryGetValue(s.Layout ?? "", out d) ? d : (s.Layout ?? "");
        }

        static string NameRuleText(int kind, LabelSpec s)
        {
            var p = new List<string>();
            if (s.Layout == "Surname" || s.SurnameOnly) p.Add("苗字のみ");
            if (s.SeparateNameLines) p.Add("上段・下段を別欄で入力（上段必須、下段が空なら上段だけ1段）");
            if (s.KatakanaOnly) p.Add("カタカナのみ");
            if (s.Reading != "") p.Add(s.Reading + "で入力");
            if (s.Reading == "半角カタカナ") p.Add("半角カナで印字");
            if (s.SpaceSurname) p.Add("2文字の名前は間に空白");
            if (s.SpaceFurigana) p.Add("ふりがなは1文字ずつ空白");
            if (s.NeedsNumber && s.Layout != "CompanyCodeName")
                p.Add((s.OptionalNumber ? "番号は任意" : "番号必須") + (s.NumberLength > 0 ? "（" + s.NumberLength + "桁）" : ""));
            if (s.Layout == "CompanyCodeName") p.Add("番号は3欄（数字-数字-数字）");
            if (s.NumberPrefix != "") p.Add("番号の前に「" + s.NumberPrefix + "」");
            if (s.NameOnlyOption) p.Add("「名前のみ」チェックあり");
            if (s.InputCaption != "") p.Add("入力欄名: " + s.InputCaption);
            return string.Join("、", p);
        }

        static string BandText(LabelSpec s)
        {
            if (s.UpperBandMm <= 0 && s.MiddleBandMm <= 0 && s.LowerBandMm <= 0) return "";
            var p = new List<string>();
            if (s.UpperBandMm > 0) p.Add("上" + Num(s.UpperBandMm) + "mm");
            if (s.MiddleBandMm > 0) p.Add("中" + Num(s.MiddleBandMm) + "mm");
            if (s.LowerBandMm > 0) p.Add("下" + Num(s.LowerBandMm) + "mm");
            return string.Join("／", p);
        }

        static string NoteText(LabelSpec s)
        {
            var p = new List<string>();
            if (s.Pending != "") p.Add("印刷保留: " + s.Pending);
            if (!string.IsNullOrEmpty(s.Note)) p.Add(s.Note);
            if (s.ColorGuide != "") p.Add("色: " + s.ColorGuide);
            if (LabelCatalog.IsHiddenCustomer(s.Customer)) p.Add("顧客一覧に出さない");
            return string.Join("\n", p);
        }

        static readonly Dictionary<string, string> LayoutNames = new Dictionary<string, string>
        {
            {"Legacy", "旧形式（会社名・氏名・番号・QR/Code39 を固定位置に印字）"},
            {"QR", "旧形式（部署・役職・氏名・番号・QR）"},
            {"Name", "1段（氏名）"},
            {"Surname", "1段（苗字）"},
            {"HeadingName", "2段（上段 定型文字／下段 氏名）"},
            {"NumberName", "2段（上段 番号／下段 氏名）"},
            {"CompanyCodeName", "2段（上段 定型文字＋3欄番号／下段 氏名）"},
            {"CohortName", "2段（上段 番号／下段 期生の丸数字＋氏名）"},
            {"PrefixName", "1段（番号の丸数字＋氏名）"},
            {"SplitNumber", "左右に同じ番号"},
            {"SplitCode", "左右に同じ記号（英字-数字）"},
            {"NumberOnly", "1段（番号）"},
            {"SizeNumber", "1段（サイズ＋番号）"},
            {"DeptOnly", "1段（部署）"},
            {"DeptName", "2段（上段 部署／下段 氏名）"},
            {"DeptNumberName", "2段（上段 部署・番号を左右／下段 氏名）"},
            {"DeptRoleName", "3段（部署／役職／氏名）"},
            {"DeptFurigana", "3段（部署・役職／ふりがな／氏名）"},
            {"OptionalHeading", "2段（上段 任意の見出し／下段 氏名）。見出しが空なら1段"},
            {"RoleName", "2段（上段 役職／下段 氏名）。役職が空なら1段"},
            {"StarRoman", "3段（☆の数／氏名／下段文字）"},
            {"RepeatName", "2段（同じ氏名を上下に）"},
            {"NameParts", "2段（上段・下段に分けた氏名）"},
            {"InitialName", "1段（氏名＋（1文字））"},
            {"InitialMixed", "1段（氏名＋大きい1文字）"},
            {"MixedName", "1段（指定部分だけ大きく）"},
            {"FreeText", "1段（自由文字）"},
            {"Fixed", "2段（定型文字のみ）"},
            {"FixedSingle", "1段（定型文字のみ）"},
            {"Blank", "無地（印字なし）"},
            {"Unavailable", "旧形式（印字対象外・設定互換用）"},
        };

        // ===== spec（プログラムが読むための構造） =====
        static JObject Spec(int kind, LabelSpec s)
        {
            Size mm = LabelCatalog.Millimetres(kind);
            var spec = new JObject();
            spec.Add("specVersion", SpecVersion);

            var app = new JObject();
            app.Add("kind", kind);
            app.Add("customerIndex", s.Customer);
            app.Add("customerReading", SafeReading(CustomerName(s.Customer)));
            app.Add("settingsIdentity", s.SettingsIdentity ?? "");
            app.Add("sourceRow", s.SourceRow);
            app.Add("previousSourceRow", s.PreviousSourceRow);
            app.Add("hiddenCustomer", s.HiddenCustomer || LabelCatalog.IsHiddenCustomer(s.Customer));
            app.Add("pending", s.Pending ?? "");
            spec.Add("app", app);

            var label = new JObject();
            label.Add("size", s.Small ? "small" : "large");
            label.Add("unknownSize", s.UnknownSize);
            label.Add("widthMm", mm.Width);
            label.Add("heightMm", mm.Height);
            label.Add("rotatePrint", kind == 1 || (kind >= 4 && !s.Small && s.Layout != "QR"));
            label.Add("renderer", Renderer(kind, s));
            label.Add("layout", s.Layout ?? "");
            spec.Add("label", label);

            var text = new JObject();
            text.Add("format", s.Format ?? "");
            text.Add("placement", s.Placement ?? "");
            text.Add("heading", s.Heading ?? "");
            text.Add("headingLines", (s.Heading ?? "").Split('\n'));
            text.Add("note", s.Note ?? "");
            text.Add("colorGuide", s.ColorGuide ?? "");
            text.Add("inputCaption", s.InputCaption ?? "");
            text.Add("numberPrefix", s.NumberPrefix ?? "");
            text.Add("samplePerson", s.SamplePerson ?? "");
            text.Add("garmentSummary", SafeGarment(s.Customer));
            text.Add("showNoteBand", MainForm.ShowsNoteBand(s));
            spec.Add("text", text);

            var fonts = new JObject();
            fonts.Add("family", s.Family ?? "");
            fonts.Add("headerFamily", s.HeaderFamily ?? "");
            fonts.Add("forceBold", s.ForceBold);
            fonts.Add("bodyBold", LabelCatalog.StyleFor(s) == FontStyle.Bold);
            fonts.Add("headerBold", LabelCatalog.StyleForHeader(s) == FontStyle.Bold);
            fonts.Add("maximumPt", s.MaximumFont);
            fonts.Add("headingPt", s.HeadingFont);
            fonts.Add("strictFont", s.StrictFont);
            fonts.Add("surnameSizing", s.SurnameSizing);
            fonts.Add("defaultHeadingPt", SafeFloat(delegate { return LabelCatalog.DefaultHeadingPt(s); }));
            fonts.Add("defaultRolePt", SafeFloat(delegate { return LabelCatalog.DefaultRolePt(s); }));
            var ui = new JObject();
            ui.Add("header", s.UsesHeaderFont);
            ui.Add("role", s.UsesRoleFont);
            ui.Add("person", s.UsesPersonFont);
            ui.Add("number", s.UsesNumberFont);
            ui.Add("lowerName", s.SeparateNameLines);
            fonts.Add("ptControls", ui);
            spec.Add("fonts", fonts);

            var bands = new JObject();
            bands.Add("upperMm", s.UpperBandMm);
            bands.Add("middleMm", s.MiddleBandMm);
            bands.Add("lowerMm", s.LowerBandMm);
            bands.Add("upperLineAlign", Align(s.UpperLineAlign));
            bands.Add("middleLineAlign", Align(s.MiddleLineAlign));
            bands.Add("lowerLineAlign", Align(s.LowerLineAlign));
            bands.Add("upperAlign", s.IndentUpper ? "near" : "center");
            bands.Add("middleAlign", Align(s.MiddleAlign));
            bands.Add("lowerAlign", Align(s.LowerAlign));
            bands.Add("indentUpper", s.IndentUpper);
            bands.Add("middleNudgeMm", s.MiddleNudge);
            spec.Add("bands", bands);

            var input = new JObject();
            input.Add("needsName", s.NeedsName);
            input.Add("needsNumber", s.NeedsNumber);
            input.Add("personMaxLength", MainForm.PersonInputMaxLength(s));
            input.Add("numberMaxLength", NumberMaxLength(kind, s));
            input.Add("numberLength", s.NumberLength);
            input.Add("optionalNumber", s.OptionalNumber);
            input.Add("nameOnlyOption", s.NameOnlyOption);
            input.Add("surnameOnly", s.SurnameOnly || s.Layout == "Surname");
            input.Add("spaceSurname", s.SpaceSurname);
            input.Add("spaceFurigana", s.SpaceFurigana);
            input.Add("katakanaOnly", s.KatakanaOnly);
            input.Add("separateNameLines", s.SeparateNameLines);
            input.Add("reading", s.Reading ?? "");
            input.Add("halfWidthKana", s.Reading == "半角カタカナ");
            string[] departments = SafeDepartments(kind);
            input.Add("departments", departments == null ? null : (object)departments);
            input.Add("departmentsCatalogField", s.Departments == null ? null : (object)s.Departments);
            input.Add("departmentFreeInput", SafeBool(delegate { return LabelCatalog.DepartmentColorFreeInput(kind); }));
            input.Add("titles", s.Titles == null ? null : (object)s.Titles);
            if (kind < 2) input.Add("legacyDigitsChoice", new object[] { 4, 5 });
            spec.Add("input", input);

            var colors = new JObject();
            colors.Add("fixedColor", s.FixedColor ?? "");
            colors.Add("white", s.White);
            colors.Add("defaultColor", DefaultColor(kind));
            colors.Add("colorCaption", s.ColorCaption ?? "");
            colors.Add("groups", s.Groups ?? new string[0]);
            colors.Add("colors", s.Colors ?? new string[0]);
            colors.Add("groupAffectsPrint", SafeBool(delegate { return LabelCatalog.ColorGroupAffectsPrint(kind); }));
            colors.Add("cohortColors", s.CohortColors == null ? null : (object)s.CohortColors);
            colors.Add("clientColorChoices", s.ClientColorChoices == null ? null : (object)s.ClientColorChoices);
            colors.Add("manualLabelColor", s.ManualLabelColor);
            colors.Add("manualColors", s.ManualLabelColor ? (object)LabelCatalog.ManualLabelColors : null);
            colors.Add("colorFromDepartment", s.ColorFromDepartment);
            if (s.Layout == "SizeNumber")
            {
                colors.Add("colorDepartments", LabelCatalog.ColorDepartments);
                colors.Add("departmentColors", LabelCatalog.DepartmentColors);
            }
            spec.Add("colors", colors);

            spec.Add("barcode", Barcode(kind, s));
            return spec;
        }

        static string Renderer(int kind, LabelSpec s)
        {
            if (kind < 4) return "legacy-" + kind;
            if (s.Layout == "QR") return "legacy-3";
            return "catalog";
        }

        static JObject Barcode(int kind, LabelSpec s)
        {
            var b = new JObject();
            int legacy = kind < 4 ? kind : s.Layout == "QR" ? 3 : -1;
            // 位置・大きさは印字座標（1/100 インチ）。BarcodeRenderer.DrawForLabel と同じ値。
            if (legacy == 0 || legacy == 1)
            {
                b.Add("type", "QR");
                b.Add("unit", "1/100inch");
                b.Add("x", legacy == 0 ? 156 : 255); b.Add("y", legacy == 0 ? 50 : 115);
                b.Add("width", legacy == 0 ? 30 : 45); b.Add("height", legacy == 0 ? 30 : 45);
                b.Add("content", "number");
            }
            else if (legacy == 2)
            {
                b.Add("type", "Code39");
                b.Add("unit", "1/100inch");
                b.Add("x", 15); b.Add("y", 100); b.Add("width", 260); b.Add("height", 60);
                b.Add("content", "number");
            }
            else if (legacy == 3)
            {
                b.Add("type", "QR");
                b.Add("unit", "1/100inch");
                b.Add("x", "centerOnNumber"); b.Add("y", 100); b.Add("width", 60); b.Add("height", 60);
                b.Add("content", "number");
            }
            else b.Add("type", "none");
            return b;
        }

        static int NumberMaxLength(int kind, LabelSpec s)
        {
            // MainForm.NumberInputMaxLength と同じ考え方（kind 0/1 は桁数選択 4/5 桁＋先頭 Y の 1 文字。ここでは 5 桁時の値）。
            if (kind < 2) return 6;
            if (kind < 4) return LabelRenderer.NumberLimits[kind];
            if (s.Layout == "QR") return 6;
            if (s.Layout == "CompanyCodeName") return LabelCatalog.CompanyCodeNumberMaxLength;
            if (s.NumberLength > 0) return s.NumberLength;
            return 10;
        }

        static string Align(StringAlignment a)
        {
            return a == StringAlignment.Near ? "near" : a == StringAlignment.Far ? "far" : "center";
        }

        static string SafeReading(string name)
        {
            try { return LabelCatalog.CustomerReading(name); } catch { return ""; }
        }

        static string SafeGarment(int customer)
        {
            try { return LabelCatalog.GarmentSummary(customer); } catch { return ""; }
        }

        delegate float FloatGetter();
        delegate bool BoolGetter();
        static object SafeFloat(FloatGetter f) { try { return f(); } catch { return null; } }
        static object SafeBool(BoolGetter f) { try { return f(); } catch { return null; } }

        static string Num(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        // ===== 小さな JSON 出力（順序を保つ） =====
        sealed class JObject
        {
            public readonly List<KeyValuePair<string, object>> Items = new List<KeyValuePair<string, object>>();
            public void Add(string key, object value) { Items.Add(new KeyValuePair<string, object>(key, value)); }
            public void Set(string key, object value)
            {
                for (int i = 0; i < Items.Count; i++)
                    if (Items[i].Key == key) { Items[i] = new KeyValuePair<string, object>(key, value); return; }
                Add(key, value);
            }
        }

        static class Json
        {
            public static void Write(StringBuilder sb, object v, int indent)
            {
                if (v == null) { sb.Append("null"); return; }
                if (v is string) { Str(sb, (string)v); return; }
                if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
                if (v is int) { sb.Append(((int)v).ToString(CultureInfo.InvariantCulture)); return; }
                if (v is float)
                {
                    float f = (float)v;
                    if (float.IsNaN(f) || float.IsInfinity(f)) sb.Append("null");
                    else sb.Append(((double)(decimal)f).ToString("R", CultureInfo.InvariantCulture));
                    return;
                }
                if (v is double) { sb.Append(((double)v).ToString("R", CultureInfo.InvariantCulture)); return; }
                JObject o = v as JObject;
                if (o != null)
                {
                    if (o.Items.Count == 0) { sb.Append("{}"); return; }
                    sb.Append("{");
                    for (int i = 0; i < o.Items.Count; i++)
                    {
                        if (i > 0) sb.Append(",");
                        sb.Append("\r\n"); Pad(sb, indent + 1);
                        Str(sb, o.Items[i].Key); sb.Append(": ");
                        Write(sb, o.Items[i].Value, indent + 1);
                    }
                    sb.Append("\r\n"); Pad(sb, indent); sb.Append("}");
                    return;
                }
                System.Collections.IEnumerable list = v as System.Collections.IEnumerable;
                if (list != null)
                {
                    var items = new List<object>();
                    foreach (object x in list) items.Add(x);
                    if (items.Count == 0) { sb.Append("[]"); return; }
                    bool simple = true;
                    foreach (object x in items) if (x is JObject) simple = false;
                    sb.Append("[");
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (i > 0) sb.Append(simple ? ", " : ",");
                        if (!simple) { sb.Append("\r\n"); Pad(sb, indent + 1); }
                        Write(sb, items[i], indent + 1);
                    }
                    if (!simple) { sb.Append("\r\n"); Pad(sb, indent); }
                    sb.Append("]");
                    return;
                }
                Str(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
            }

            static void Pad(StringBuilder sb, int indent) { sb.Append(' ', indent * 2); }

            static void Str(StringBuilder sb, string s)
            {
                sb.Append('"');
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                            else sb.Append(c);
                            break;
                    }
                }
                sb.Append('"');
            }
        }
    }
}
