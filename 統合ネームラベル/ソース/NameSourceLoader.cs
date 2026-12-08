using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Web.Script.Serialization;

namespace UnifiedLabels
{
    public sealed class LoadedCatalog
    {
        public LabelSpec[] Items = new LabelSpec[0];
        public string[] Customers = new string[0];
        public Dictionary<string, string> Readings = new Dictionary<string, string>();
        public HashSet<string> HiddenCustomerNames = new HashSet<string>();
        public HashSet<int> HiddenCustomerIndices = new HashSet<int>();
        public string Revision = "";
        public string GeneratedAt = "";
    }

    /// <summary>
    /// 指示書デスク API（/api/name-source/v1/rows）の JSON（schemaVersion 1, rows[], spec）から
    /// LabelCatalog の形式一覧・顧客一覧・読み・非表示顧客を組み立てる。
    /// </summary>
    public static class NameSourceLoader
    {
        public static LoadedCatalog ParseJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException("ラベル定義の JSON が空です。");

            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            IDictionary root = serializer.DeserializeObject(json) as IDictionary;
            if (root == null)
                throw new InvalidOperationException("ラベル定義の JSON 形式が不正です。");

            int schemaVersion = Int(root, "schemaVersion", 0);
            if (schemaVersion != 1)
                throw new InvalidOperationException("未対応の schemaVersion です（" + schemaVersion + "）。");

            IEnumerable rowsObj = root.Contains("rows") ? root["rows"] as IEnumerable : null;
            if (rowsObj == null)
                throw new InvalidOperationException("JSON に rows が含まれていません。");

            var result = new LoadedCatalog
            {
                Revision = Str(root, "revision"),
                GeneratedAt = Str(root, "generatedAt")
            };

            var rowEntries = new List<RowEntry>();
            RowEntry lastRow = null;

            foreach (object item in rowsObj)
            {
                IDictionary row = item as IDictionary;
                if (row == null) continue;
                string rowKind = Str(row, "kind");
                if (string.Equals(rowKind, "note", StringComparison.OrdinalIgnoreCase))
                {
                    if (lastRow != null) ApplyNoteRow(lastRow.Spec, Str(row, "note"));
                    continue;
                }
                if (!string.Equals(rowKind, "row", StringComparison.OrdinalIgnoreCase)) continue;

                IDictionary specObj = Dict(row, "spec");
                if (specObj == null) continue;

                RowEntry entry = ParseRow(row, specObj);
                rowEntries.Add(entry);
                lastRow = entry;
            }

            if (rowEntries.Count == 0)
                throw new InvalidOperationException("読み込めるラベル形式が 0 件です。");

            // 顧客配列を構築（app.customerIndex の配置を極力維持し、未指定分は末尾に割り当て）
            int maxCustomerIndex = -1;
            foreach (RowEntry e in rowEntries)
                if (e.CustomerIndex > maxCustomerIndex) maxCustomerIndex = e.CustomerIndex;

            var customerList = new List<string>();
            for (int i = 0; i <= maxCustomerIndex; i++) customerList.Add("");

            var nameToIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (RowEntry e in rowEntries)
            {
                string cname = e.CustomerName ?? "";
                int idx = e.CustomerIndex;
                if (idx >= 0 && idx < customerList.Count)
                {
                    if (string.IsNullOrEmpty(customerList[idx])) customerList[idx] = cname;
                    if (!string.IsNullOrEmpty(cname) && !nameToIndex.ContainsKey(cname)) nameToIndex[cname] = idx;
                }
                else
                {
                    int existing;
                    if (!string.IsNullOrEmpty(cname) && nameToIndex.TryGetValue(cname, out existing))
                    {
                        idx = existing;
                    }
                    else
                    {
                        idx = customerList.Count;
                        customerList.Add(cname);
                        if (!string.IsNullOrEmpty(cname)) nameToIndex[cname] = idx;
                    }
                }

                e.Spec.Customer = idx;
                if (!string.IsNullOrEmpty(cname) && !string.IsNullOrEmpty(e.CustomerReading))
                    result.Readings[cname] = e.CustomerReading;
                if (e.HiddenCustomer)
                {
                    result.HiddenCustomerIndices.Add(idx);
                    if (!string.IsNullOrEmpty(cname)) result.HiddenCustomerNames.Add(cname);
                }
            }

            // 形式配列を app.kind 昇順で構築（従来の kind インデックスと完全一致させる）
            bool allIndexed = true;
            int maxKind = -1;
            var seenKinds = new HashSet<int>();
            foreach (RowEntry e in rowEntries)
            {
                if (e.AppKind < 0 || !seenKinds.Add(e.AppKind)) { allIndexed = false; break; }
                if (e.AppKind > maxKind) maxKind = e.AppKind;
            }

            LabelSpec[] items;
            if (allIndexed && maxKind == rowEntries.Count - 1)
            {
                items = new LabelSpec[rowEntries.Count];
                foreach (RowEntry e in rowEntries) items[e.AppKind] = e.Spec;
            }
            else
            {
                rowEntries.Sort(delegate (RowEntry a, RowEntry b)
                {
                    int ak = a.AppKind >= 0 ? a.AppKind : int.MaxValue;
                    int bk = b.AppKind >= 0 ? b.AppKind : int.MaxValue;
                    return ak.CompareTo(bk);
                });
                items = new LabelSpec[rowEntries.Count];
                for (int i = 0; i < rowEntries.Count; i++) items[i] = rowEntries[i].Spec;
            }

            result.Customers = customerList.ToArray();
            result.Items = items;
            return result;
        }

        sealed class RowEntry
        {
            public int AppKind = -1;
            public int CustomerIndex = -1;
            public string CustomerName = "";
            public string CustomerReading = "";
            public bool HiddenCustomer;
            public LabelSpec Spec;
        }

        static RowEntry ParseRow(IDictionary row, IDictionary spec)
        {
            IDictionary app = Dict(spec, "app") ?? new Dictionary<string, object>();
            IDictionary label = Dict(spec, "label") ?? new Dictionary<string, object>();
            IDictionary text = Dict(spec, "text") ?? new Dictionary<string, object>();
            IDictionary fonts = Dict(spec, "fonts") ?? new Dictionary<string, object>();
            IDictionary bands = Dict(spec, "bands") ?? new Dictionary<string, object>();
            IDictionary input = Dict(spec, "input") ?? new Dictionary<string, object>();
            IDictionary colors = Dict(spec, "colors") ?? new Dictionary<string, object>();

            int appKind = Int(app, "kind", -1);
            int customerIndex = Int(app, "customerIndex", -1);
            string customerName = Str(row, "customer");
            string customerReading = Str(app, "customerReading");
            bool hiddenCustomer = Bool(app, "hiddenCustomer", false);

            bool small = string.Equals(Str(label, "size"), "small", StringComparison.OrdinalIgnoreCase);
            string layout = Str(label, "layout");
            string family = Str(fonts, "family");
            // 大名前だけ、spec にフォントが無いときネーム情報の「フォント」列を使う。ほかの形式は変えない。
            if (layout == BigNameLabel.LayoutName && family.Trim().Length == 0)
                family = Str(row, "font").Trim();
            string format = Str(text, "format");
            if (string.IsNullOrEmpty(format)) format = Str(row, "form_name");
            string placement = Str(text, "placement");
            if (string.IsNullOrEmpty(placement)) placement = Str(row, "placement");
            string heading = Str(text, "heading");
            string note = Str(text, "note");
            bool white = Bool(colors, "white", false);

            var s = new LabelSpec(
                customerIndex >= 0 ? customerIndex : 0,
                format, small, layout, family, placement, heading, note, white)
            {
                HasApiSpec = true,
                SettingsIdentity = Str(app, "settingsIdentity"),
                Memo = Str(row, "memo").Trim(),
                SourceRow = Int(app, "sourceRow", 0),
                PreviousSourceRow = Int(app, "previousSourceRow", 0),
                HiddenCustomer = hiddenCustomer,
                Pending = Str(app, "pending"),

                UnknownSize = Bool(label, "unknownSize", false),
                RotatePrintOverride = NullableBool(label, "rotatePrint"),
                RendererKind = Str(label, "renderer"),

                ColorGuide = Str(text, "colorGuide"),
                InputCaption = Str(text, "inputCaption"),
                NumberPrefix = Str(text, "numberPrefix"),
                SamplePerson = Str(text, "samplePerson"),
                GarmentSummaryOverride = Str(text, "garmentSummary"),
                ShowNoteBandOverride = NullableBool(text, "showNoteBand"),

                HeaderFamily = Str(fonts, "headerFamily"),
                ForceBold = Bool(fonts, "forceBold", false),
                MaximumFont = Float(fonts, "maximumPt", 0f),
                HeadingFont = Float(fonts, "headingPt", 0f),
                StrictFont = Bool(fonts, "strictFont", false),
                SurnameSizing = Bool(fonts, "surnameSizing", false),
                DefaultHeadingPtOverride = Float(fonts, "defaultHeadingPt", 0f),
                DefaultRolePtOverride = Float(fonts, "defaultRolePt", 0f),

                UpperBandMm = Float(bands, "upperMm", 0f),
                MiddleBandMm = Float(bands, "middleMm", 0f),
                LowerBandMm = Float(bands, "lowerMm", 0f),
                UpperLineAlign = ParseAlign(Str(bands, "upperLineAlign")),
                MiddleLineAlign = ParseAlign(Str(bands, "middleLineAlign")),
                LowerLineAlign = ParseAlign(Str(bands, "lowerLineAlign")),
                MiddleAlign = ParseAlign(Str(bands, "middleAlign")),
                LowerAlign = ParseAlign(Str(bands, "lowerAlign")),
                IndentUpper = Bool(bands, "indentUpper", false),
                MiddleNudge = Float(bands, "middleNudgeMm", 0f),

                PersonMaxLengthOverride = Int(input, "personMaxLength", 0),
                NumberMaxLengthOverride = Int(input, "numberMaxLength", 0),
                NumberLength = Int(input, "numberLength", 0),
                OptionalNumber = Bool(input, "optionalNumber", false),
                NameOnlyOption = Bool(input, "nameOnlyOption", false),
                SurnameOnly = Bool(input, "surnameOnly", false) && layout != "Surname",
                SpaceSurname = Bool(input, "spaceSurname", false),
                SpaceFurigana = Bool(input, "spaceFurigana", false),
                KatakanaOnly = Bool(input, "katakanaOnly", false),
                SeparateNameLines = Bool(input, "separateNameLines", false),
                Reading = Str(input, "reading"),
                Departments = StrArray(input, "departments"),
                DepartmentFreeInputOverride = NullableBool(input, "departmentFreeInput"),
                Titles = StrArray(input, "titles"),

                FixedColor = Str(colors, "fixedColor"),
                DefaultColor = Str(colors, "defaultColor"),
                ColorCaption = Str(colors, "colorCaption", "区分"),
                Groups = StrArray(colors, "groups") ?? new string[0],
                Colors = StrArray(colors, "colors") ?? new string[0],
                GroupAffectsPrintOverride = NullableBool(colors, "groupAffectsPrint"),
                CohortColors = StrArray(colors, "cohortColors"),
                ClientColorChoices = StrArray(colors, "clientColorChoices"),
                ManualLabelColor = Bool(colors, "manualLabelColor", false),
                ManualColorsOverride = StrArray(colors, "manualColors"),
                ColorFromDepartment = Bool(colors, "colorFromDepartment", false),
                ColorDepartmentsOverride = StrArray(colors, "colorDepartments"),
                DepartmentColorsOverride = StrArray(colors, "departmentColors")
            };

            if (string.IsNullOrEmpty(s.ColorCaption)) s.ColorCaption = "区分";

            return new RowEntry
            {
                AppKind = appKind,
                CustomerIndex = customerIndex,
                CustomerName = customerName,
                CustomerReading = customerReading,
                HiddenCustomer = hiddenCustomer,
                Spec = s
            };
        }

        static void ApplyNoteRow(LabelSpec spec, string noteText)
        {
            if (spec == null || string.IsNullOrWhiteSpace(noteText)) return;
            string t = noteText.Trim();
            if (t.StartsWith("部署:", StringComparison.Ordinal) || t.StartsWith("部署：", StringComparison.Ordinal))
            {
                if (spec.Departments == null || spec.Departments.Length == 0)
                {
                    string body = t.Substring(3).Trim();
                    string[] parts = SplitNoteList(body);
                    if (parts.Length > 0) spec.Departments = parts;
                }
            }
            else if (t.StartsWith("役職:", StringComparison.Ordinal) || t.StartsWith("役職：", StringComparison.Ordinal))
            {
                if (spec.Titles == null || spec.Titles.Length == 0)
                {
                    string body = t.Substring(3).Trim();
                    string[] parts = SplitNoteList(body);
                    if (parts.Length > 0) spec.Titles = parts;
                }
            }
        }

        static string[] SplitNoteList(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return new string[0];
            string[] raw = body.Split(new[] { '、', ',' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new List<string>();
            foreach (string item in raw)
            {
                string trimmed = item.Trim();
                if (!string.IsNullOrEmpty(trimmed)) list.Add(trimmed);
            }
            return list.ToArray();
        }

        static IDictionary Dict(IDictionary d, string key)
        {
            if (d == null || !d.Contains(key)) return null;
            return d[key] as IDictionary;
        }

        static string Str(IDictionary d, string key, string fallback = "")
        {
            if (d == null || !d.Contains(key) || d[key] == null) return fallback;
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? fallback;
        }

        static int Int(IDictionary d, string key, int fallback)
        {
            if (d == null || !d.Contains(key) || d[key] == null) return fallback;
            try { return Convert.ToInt32(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static float Float(IDictionary d, string key, float fallback)
        {
            if (d == null || !d.Contains(key) || d[key] == null) return fallback;
            try { return Convert.ToSingle(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static bool Bool(IDictionary d, string key, bool fallback)
        {
            if (d == null || !d.Contains(key) || d[key] == null) return fallback;
            try { return Convert.ToBoolean(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static bool? NullableBool(IDictionary d, string key)
        {
            if (d == null || !d.Contains(key) || d[key] == null) return null;
            try { return Convert.ToBoolean(d[key], CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        static string[] StrArray(IDictionary d, string key)
        {
            if (d == null || !d.Contains(key) || d[key] == null) return null;
            IEnumerable seq = d[key] as IEnumerable;
            if (seq == null || d[key] is string) return null;
            var list = new List<string>();
            foreach (object o in seq) list.Add(o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture) ?? "");
            return list.ToArray();
        }

        static StringAlignment ParseAlign(string value)
        {
            if (string.Equals(value, "near", StringComparison.OrdinalIgnoreCase)) return StringAlignment.Near;
            if (string.Equals(value, "far", StringComparison.OrdinalIgnoreCase)) return StringAlignment.Far;
            return StringAlignment.Center;
        }
    }
}
