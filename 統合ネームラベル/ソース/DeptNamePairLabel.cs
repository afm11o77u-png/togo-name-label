using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Xml;

namespace UnifiedLabels
{
    /// <summary>部署・氏名2段の1行。画面の一覧と印刷で同じ中身を使う。</summary>
    public sealed class DeptNamePairEntry
    {
        public bool TwoTier = true;
        public string Department = "";
        public string Title = "";
        public string Person = "";
        public int Copies = 3;
    }

    /// <summary>
    /// 部署・氏名2段。用紙に 50mm 幅のラベルを左右2枚。
    /// layout が DeptNamePair（100×24mm）または DeptNamePair35（100×35mm）のとき使う。
    /// 描き方は共通で、用紙と文字の大きさだけ Profile で切り替える。書体・プリンター・回転はここで固定する。
    /// </summary>
    public static class DeptNamePairLabel
    {
        public const string LayoutName = "DeptNamePair";
        public const string Layout35Name = "DeptNamePair35";
        /// <summary>印刷の回し方。小ネーム 50×24 に合わせ、回さない。実機で向きが違う・逆さなら 90f か -90f だけ変える。</summary>
        public const float RotateDegrees = 0f;
        public const float PaperWidthMm = 100f, PaperHeightMm = 24f;
        public const float LabelWidthMm = 50f, LabelHeightMm = 24f;

        /// <summary>上段（部署名と役職）の縦の中心。ラベル上端から（mm）。</summary>
        const float UpperCenterMm = 5.5f;
        /// <summary>下段（氏名）の縦の中心。ラベル上端から（mm）。</summary>
        const float LowerCenterMm = 16f;
        /// <summary>1段のときの縦の中心。ラベル上端から（mm）。</summary>
        const float SingleCenterMm = 12f;
        /// <summary>上段で部署名と役職の間（mm）。印字しない。</summary>
        const float DeptTitleGapMm = 3.3f;
        /// <summary>下段で氏名のかたまりの間（mm）。印字しない。</summary>
        const float NameGapMm = 5f;
        /// <summary>文字を収める幅（mm）。50mm の左右に 1mm ずつ余白。</summary>
        const float FitWidthMm = 48f;

        /// <summary>上段の文字サイズ（pt）。文字数は部署名と役職を合わせ、スペースは数えない。2〜6字は UpperPt2。10字以上は UpperPt10 から小さくする。1字も UpperPt2。</summary>
        const float UpperPt2 = 19.5f, UpperPt7 = 17.5f, UpperPt8 = 16.5f, UpperPt9 = 15.5f, UpperPt10 = 15.5f;
        /// <summary>下段の文字サイズ（pt）。文字数は氏名で、スペースは数えない。1字も LowerPt2。9字以上は LowerPt9 から小さくする。</summary>
        const float LowerPt2 = 36.5f, LowerPt3 = 34f, LowerPt5 = 29.5f, LowerPt6 = 30.5f, LowerPt7 = 29f, LowerPt8 = 25f, LowerPt9 = 25f;
        /// <summary>1段の文字サイズ（pt）。3字以下と4字は SinglePt3。5字以上は SinglePt5 から小さくする。</summary>
        const float SinglePt3 = 46f, SinglePt4 = 46f, SinglePt5 = 37.5f;

        const int PaperWidthHundredths = 394, PaperHeightHundredths = 94, PaperTolerance = 4;
        const float WideBoxMm = 2000f;

        /// <summary>50×24 と 50×35 で違う用紙・位置・収める幅。描き方は共通。</summary>
        private sealed class Profile
        {
            public readonly float PaperHeightMm;
            public readonly int PaperHeightHundredths;
            public readonly float LabelHeightMm;
            public readonly float UpperCenterMm;
            public readonly float LowerCenterMm;
            public readonly float SingleCenterMm;
            public readonly float DeptTitleGapMm;
            public readonly float FitWidthMm;
            public readonly bool ScaleXOnly;
            /// <summary>回転するときだけ使う用紙の高さ（1/100インチ）。</summary>
            public readonly float RotationHeightHundredths;
            public readonly string DisplayName;
            public readonly string SizeText;

            public Profile(float paperHeightMm, int paperHeightHundredths, float labelHeightMm,
                float upperCenterMm, float lowerCenterMm, float singleCenterMm, float deptTitleGapMm,
                float fitWidthMm, bool scaleXOnly, float rotationHeightHundredths, string displayName, string sizeText)
            {
                PaperHeightMm = paperHeightMm;
                PaperHeightHundredths = paperHeightHundredths;
                LabelHeightMm = labelHeightMm;
                UpperCenterMm = upperCenterMm;
                LowerCenterMm = lowerCenterMm;
                SingleCenterMm = singleCenterMm;
                DeptTitleGapMm = deptTitleGapMm;
                FitWidthMm = fitWidthMm;
                ScaleXOnly = scaleXOnly;
                RotationHeightHundredths = rotationHeightHundredths;
                DisplayName = displayName;
                SizeText = sizeText;
            }
        }

        /// <summary>50×24。上の定数をそのまま使う。</summary>
        static readonly Profile Profile24 = new Profile(
            PaperHeightMm, PaperHeightHundredths, LabelHeightMm,
            UpperCenterMm, LowerCenterMm, SingleCenterMm, DeptTitleGapMm,
            FitWidthMm, false, 94.5f,
            "部署・氏名2段（左右 50 × 24mm）", "100 × 24mm");
        /// <summary>50×35。1行が 46mm を超えるときは横だけ縮める。</summary>
        static readonly Profile Profile35 = new Profile(
            35f, 138, 35f,
            9.7f, 24.4f, 17.5f, 3.3f,
            46f, true, 137.8f,
            "部署・氏名2段（左右 50 × 35mm）", "100 × 35mm");

        static Profile ProfileOf(LabelSpec spec)
        {
            return Is35(spec) ? Profile35 : Profile24;
        }

        /// <summary>画面プレビューが読む、いま一覧に入っている行。印刷の PrintPage では使わない。</summary>
        public static DeptNamePairEntry[] ScreenRows;

        /// <summary>部署・氏名2段を太字で描く。画面の「太字」チェック。最初は太字。保存しない。</summary>
        public static bool Bold = true;

        static FontStyle PairFontStyle()
        {
            return Bold ? FontStyle.Bold : FontStyle.Regular;
        }

        public static bool Is35(LabelSpec s) { return s != null && s.Layout == Layout35Name; }

        public static bool IsDeptNamePair(LabelSpec s) { return s != null && (s.Layout == LayoutName || s.Layout == Layout35Name); }

        public static Size Millimetres(LabelSpec spec)
        {
            Profile profile = ProfileOf(spec);
            return new Size((int)PaperWidthMm, (int)profile.PaperHeightMm);
        }

        public static string SizeText(LabelSpec spec) { return ProfileOf(spec).SizeText; }

        public static string DisplayName(LabelSpec spec) { return ProfileOf(spec).DisplayName; }

        /// <summary>100×24mm または 100×35mm に近い寸法（縦横の入れ替わりも可）。差は 1mm（1/100インチで 4）。</summary>
        public static bool IsPaperOk(PaperSize paper, LabelSpec spec)
        {
            if(paper == null) return false;
            int height = ProfileOf(spec).PaperHeightHundredths;
            bool landscape = Math.Abs(paper.Width - PaperWidthHundredths) <= PaperTolerance
                && Math.Abs(paper.Height - height) <= PaperTolerance;
            bool swapped = Math.Abs(paper.Width - height) <= PaperTolerance
                && Math.Abs(paper.Height - PaperWidthHundredths) <= PaperTolerance;
            return landscape || swapped;
        }

        /// <summary>横100×縦が形式の高さに近い用紙を先に選ぶ。無ければ縦横が入れ替わった用紙。どちらも無ければ null。</summary>
        public static PaperSize ChoosePaper(System.Collections.IEnumerable available, LabelSpec spec)
        {
            if(available == null) return null;
            int height = ProfileOf(spec).PaperHeightHundredths;
            PaperSize swapped = null;
            foreach(object item in available) {
                PaperSize paper = item as PaperSize;
                if(paper == null) continue;
                bool wide = Math.Abs(paper.Width - PaperWidthHundredths) <= PaperTolerance
                    && Math.Abs(paper.Height - height) <= PaperTolerance;
                if(wide) return paper;
                if(swapped == null && IsPaperOk(paper, spec)) swapped = paper;
            }
            return swapped;
        }

        /// <summary>印刷できない理由。問題が無ければ null。行番号は一覧の上から（1始まり）。</summary>
        public static string Validate(IList<DeptNamePairEntry> rows)
        {
            if(rows == null || rows.Count == 0) return "入力してください。";
            bool any = false;
            for(int i = 0; i < rows.Count; i++) {
                DeptNamePairEntry row = rows[i];
                if(row == null || IsSkippable(row)) continue;
                string line = (i + 1).ToString(CultureInfo.InvariantCulture);
                if(row.TwoTier) {
                    if(IsBlank(row.Person) && !IsBlank(row.Department))
                        return line + "行目：氏名を入力してください。";
                    if(IsBlank(row.Person) && IsBlank(row.Department) && !IsBlank(row.Title))
                        return line + "行目：氏名を入力してください。";
                } else if(IsBlank(row.Department)) {
                    return line + "行目：印字する文字を入力してください。";
                }
                if(row.Copies < 1 || row.Copies > 30) return line + "行目：枚数は1〜30で入力してください。";
                any = true;
            }
            return any ? null : "入力してください。";
        }

        /// <summary>印字するラベルを、左・右・次の用紙の順に並べる。空の2段は飛ばす。</summary>
        public static List<DeptNamePairEntry> Expand(IList<DeptNamePairEntry> rows)
        {
            List<DeptNamePairEntry> slots = new List<DeptNamePairEntry>();
            if(rows == null) return slots;
            for(int i = 0; i < rows.Count; i++) {
                DeptNamePairEntry row = rows[i];
                if(row == null || IsSkippable(row)) continue;
                if(row.TwoTier && IsBlank(row.Person)) continue;
                if(!row.TwoTier && IsBlank(row.Department)) continue;
                if(row.Copies < 1 || row.Copies > 30) continue;
                for(int n = 0; n < row.Copies; n++) slots.Add(row);
            }
            return slots;
        }

        /// <summary>画面プレビュー。1ページ目（左・右）と、左右の境目の点線。</summary>
        public static void DrawScreenPage(Graphics g, DeptNamePairEntry[] rows, LabelSpec spec)
        {
            if(g == null) return;
            DrawPage(g, Expand(rows), 0, true, ProfileOf(spec));
        }

        /// <summary>
        /// 印刷または印刷プレビューの1ページ。単位を 1/100インチにし、回転と印字位置調整を足してから左右を描く。
        /// 次のページがあれば true。
        /// </summary>
        public static bool DrawPrintPage(Graphics g, IList<DeptNamePairEntry> slots, int page, PrintOffset offset, bool guides, LabelSpec spec)
        {
            if(g == null) return false;
            Profile profile = ProfileOf(spec);
            GraphicsState state = g.Save();
            try {
                g.PageUnit = GraphicsUnit.Inch;
                g.ScaleTransform(0.01f, 0.01f);
                ApplyRotation(g, profile);
                if(offset != null) g.TranslateTransform((float)offset.X / .254f, (float)offset.Y / .254f);
                DrawPage(g, slots, page, guides, profile);
            } finally { g.Restore(state); }
            int next = (page + 1) * 2;
            return slots != null && next < slots.Count;
        }

        /// <summary>ネーム情報の一覧と、このパソコンで覚えた値を合わせる。同じものは1つ。</summary>
        public static string[] DepartmentChoices(LabelSpec spec)
        {
            return MergeChoices(spec == null ? null : spec.Departments, RememberedDepartments());
        }

        /// <summary>ネーム情報の役職と、このパソコンで覚えた役職を合わせる。</summary>
        public static string[] TitleChoices(LabelSpec spec)
        {
            return MergeChoices(spec == null ? null : spec.Titles, RememberedTitles());
        }

        /// <summary>空白以外の部署名・役職を覚え、dept-name-pair-lists.xml に保存する。</summary>
        public static void Remember(IList<string> departments, IList<string> titles)
        {
            EnsureMemory();
            bool changed = false;
            if(departments != null) foreach(string value in departments) changed |= AddUnique(rememberedDepartments, value);
            if(titles != null) foreach(string value in titles) changed |= AddUnique(rememberedTitles, value);
            if(!changed) return;
            try { SaveMemory(); }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }

        static void DrawPage(Graphics g, IList<DeptNamePairEntry> slots, int page, bool guides, Profile profile)
        {
            int index = page * 2;
            if(slots != null && index >= 0 && index < slots.Count) DrawLabel(g, slots[index], 0f, profile);
            if(slots != null && index + 1 < slots.Count) DrawLabel(g, slots[index + 1], LabelWidthMm, profile);
            if(guides) DrawCenterGuide(g, profile);
        }

        /// <summary>プレビューだけの左右の境目（50mm）。印刷では呼ばない。</summary>
        static void DrawCenterGuide(Graphics g, Profile profile)
        {
            float x = Mm(LabelWidthMm);
            float y1 = Mm(1f);
            float y2 = Mm(profile.LabelHeightMm - 1f);
            using(Pen pen = new Pen(Color.FromArgb(150, 160, 170), 0.9f)) {
                pen.DashStyle = DashStyle.Dash;
                g.DrawLine(pen, x, y1, x, y2);
            }
        }

        static void DrawLabel(Graphics g, DeptNamePairEntry row, float originMm, Profile profile)
        {
            if(row == null) return;
            float origin = Mm(originMm);
            if(!row.TwoTier) {
                string department = Clean(row.Department);
                if(department.Length == 0) return;
                DrawGrouped(g, new string[] { department }, origin, Mm(profile.SingleCenterMm), SinglePoint(BigNameLabel.LengthWithoutSpaces(department), profile), 0f, profile);
                return;
            }
            string dept = Clean(row.Department);
            string title = Clean(row.Title);
            List<string> upper = new List<string>();
            if(dept.Length > 0) upper.Add(dept);
            if(title.Length > 0) upper.Add(title);
            if(upper.Count > 0) {
                int letters = BigNameLabel.LengthWithoutSpaces(dept) + BigNameLabel.LengthWithoutSpaces(title);
                float gap = upper.Count >= 2 ? profile.DeptTitleGapMm : 0f;
                DrawGrouped(g, upper.ToArray(), origin, Mm(profile.UpperCenterMm), UpperPoint(letters, profile), gap, profile);
            }
            string[] names = SplitName(row.Person);
            if(names.Length > 0) {
                int letters = 0;
                for(int i = 0; i < names.Length; i++) letters += BigNameLabel.LengthWithoutSpaces(names[i]);
                float gap = names.Length >= 2 ? NameGapMmFor(letters, profile) : 0f;
                DrawGrouped(g, names, origin, Mm(profile.LowerCenterMm), LowerPoint(letters, profile), gap, profile);
            }
        }

        /// <summary>
        /// かたまりを左右中央に置く。50×24 ははみ出すとき pt と間を同じ割合で小さくし、横幅は縮めない。
        /// 50×35 は pt を変えず、46mm を超えるときだけ横を縮める。
        /// </summary>
        static void DrawGrouped(Graphics g, string[] parts, float originX, float centerY, float startPt, float gapMm, Profile profile)
        {
            if(parts == null || parts.Length == 0 || startPt <= 0f) return;
            float limit = Mm(profile.FitWidthMm);
            float nominalGap = Mm(gapMm);
            float pt = startPt;
            float gap = nominalGap;
            float scaleX = 1f;
            if(profile.ScaleXOnly) {
                float width = MeasureGrouped(g, parts, pt, gap);
                if(width > limit) scaleX = limit / width;
            } else {
                for(int step = 0; step < 16; step++) {
                    float width = MeasureGrouped(g, parts, pt, gap);
                    if(width <= limit || pt <= 1.01f) break;
                    float next = Math.Max(1f, pt * (limit / Math.Max(width, 0.01f)));
                    if(next >= pt - 0.01f) { pt = Math.Max(1f, pt - 0.5f); gap = nominalGap * (pt / startPt); break; }
                    pt = next;
                    gap = nominalGap * (pt / startPt);
                }
            }
            float centerX = originX + Mm(LabelWidthMm / 2f);
            float box = Mm(WideBoxMm);
            using(Font font = new Font(BigNameLabel.FontFamily, pt * 100f / 72f, PairFontStyle(), GraphicsUnit.Pixel))
            using(StringFormat measure = new StringFormat(StringFormat.GenericTypographic)) {
                measure.FormatFlags |= StringFormatFlags.NoWrap;
                float[] widths = new float[parts.Length];
                float total = 0f;
                for(int i = 0; i < parts.Length; i++) {
                    widths[i] = g.MeasureString(parts[i], font, new PointF(0, 0), measure).Width;
                    total += widths[i];
                }
                if(parts.Length > 1) total += gap * (parts.Length - 1);
                using(StringFormat format = new StringFormat(StringFormat.GenericTypographic)) {
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    format.FormatFlags |= StringFormatFlags.NoClip;
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    GraphicsState state = g.Save();
                    try {
                        g.TranslateTransform(centerX, centerY);
                        if(scaleX < 1f) g.ScaleTransform(scaleX, 1f);
                        float left = -total / 2f;
                        for(int i = 0; i < parts.Length; i++) {
                            float center = left + widths[i] / 2f;
                            GraphicsState partState = g.Save();
                            try {
                                g.TranslateTransform(center, 0f);
                                g.DrawString(parts[i], font, Brushes.Black, new RectangleF(-box / 2f, -box / 2f, box, box), format);
                            } finally { g.Restore(partState); }
                            left += widths[i] + gap;
                        }
                    } finally { g.Restore(state); }
                }
            }
        }

        static float MeasureGrouped(Graphics g, string[] parts, float pt, float gap)
        {
            using(Font font = new Font(BigNameLabel.FontFamily, pt * 100f / 72f, PairFontStyle(), GraphicsUnit.Pixel))
            using(StringFormat measure = new StringFormat(StringFormat.GenericTypographic)) {
                measure.FormatFlags |= StringFormatFlags.NoWrap;
                float total = 0f;
                for(int i = 0; i < parts.Length; i++)
                    total += g.MeasureString(parts[i], font, new PointF(0, 0), measure).Width;
                if(parts.Length > 1) total += gap * (parts.Length - 1);
                return total;
            }
        }

        static float UpperPoint(int letters, Profile profile)
        {
            if(profile == Profile35) {
                if(letters <= 2) return 31f;
                if(letters <= 4) return 27f;
                return 26f;
            }
            if(letters <= 6) return UpperPt2;
            if(letters == 7) return UpperPt7;
            if(letters == 8) return UpperPt8;
            if(letters == 9) return UpperPt9;
            return UpperPt10;
        }

        static float LowerPoint(int letters, Profile profile)
        {
            if(profile == Profile35) return letters <= 4 ? 44.5f : 37f;
            if(letters <= 2) return LowerPt2;
            if(letters <= 4) return LowerPt3;
            if(letters == 5) return LowerPt5;
            if(letters == 6) return LowerPt6;
            if(letters == 7) return LowerPt7;
            if(letters == 8) return LowerPt8;
            return LowerPt9;
        }

        static float SinglePoint(int letters, Profile profile)
        {
            if(profile == Profile35) return letters <= 4 ? 45f : 42.5f;
            if(letters <= 3) return SinglePt3;
            if(letters == 4) return SinglePt4;
            return SinglePt5;
        }

        static float NameGapMmFor(int letters, Profile profile)
        {
            if(profile == Profile35) return letters <= 4 ? 7f : 3f;
            return NameGapMm;
        }

        static string[] SplitName(string person)
        {
            string cleaned = Clean(person);
            if(cleaned.Length == 0) return new string[0];
            return cleaned.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static string Clean(string value)
        {
            return (value ?? "").Replace('　', ' ').Trim();
        }

        static bool IsBlank(string value)
        {
            return Clean(value).Length == 0;
        }

        /// <summary>2段で部署名・役職・氏名がすべて空。印字しない。</summary>
        static bool IsSkippable(DeptNamePairEntry row)
        {
            return row.TwoTier && IsBlank(row.Department) && IsBlank(row.Title) && IsBlank(row.Person);
        }

        static void ApplyRotation(Graphics g, Profile profile)
        {
            if(RotateDegrees == 0f) return;
            const float paperWidth = 393.7f;
            float paperHeight = profile.RotationHeightHundredths;
            if(RotateDegrees == -90f) { g.RotateTransform(-90f); g.TranslateTransform(-paperHeight, 0f); return; }
            g.RotateTransform(RotateDegrees);
            if(RotateDegrees == 90f) g.TranslateTransform(0f, -paperWidth);
            else g.TranslateTransform(-paperHeight, 0f);
        }

        static float Mm(float millimetres) { return millimetres / 0.254f; }

        static string[] MergeChoices(string[] specified, List<string> remembered)
        {
            List<string> list = new List<string>();
            list.Add("");
            AddAll(list, specified);
            if(remembered != null) AddAll(list, remembered.ToArray());
            return list.ToArray();
        }

        static void AddAll(List<string> list, string[] values)
        {
            if(values == null) return;
            for(int i = 0; i < values.Length; i++) AddUnique(list, values[i]);
        }

        static bool AddUnique(List<string> list, string value)
        {
            string text = Clean(value);
            if(text.Length == 0) return false;
            for(int i = 0; i < list.Count; i++) if(list[i] == text) return false;
            list.Add(text);
            return true;
        }

        static List<string> rememberedDepartments, rememberedTitles;

        static void EnsureMemory()
        {
            if(rememberedDepartments != null) return;
            rememberedDepartments = new List<string>();
            rememberedTitles = new List<string>();
            string path = MemoryPath();
            if(!File.Exists(path)) return;
            try {
                XmlDocument document = new XmlDocument();
                document.Load(path);
                foreach(XmlNode node in document.SelectNodes("/lists/department")) AddUnique(rememberedDepartments, node.InnerText);
                foreach(XmlNode node in document.SelectNodes("/lists/title")) AddUnique(rememberedTitles, node.InnerText);
            } catch(XmlException) { } catch(IOException) { }
        }

        static List<string> RememberedDepartments()
        {
            EnsureMemory();
            return rememberedDepartments;
        }

        static List<string> RememberedTitles()
        {
            EnsureMemory();
            return rememberedTitles;
        }

        static void SaveMemory()
        {
            string path = MemoryPath();
            string folder = Path.GetDirectoryName(path);
            if(!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            XmlDocument document = new XmlDocument();
            XmlElement root = document.CreateElement("lists");
            document.AppendChild(root);
            for(int i = 0; i < rememberedDepartments.Count; i++) AppendItem(document, root, "department", rememberedDepartments[i]);
            for(int i = 0; i < rememberedTitles.Count; i++) AppendItem(document, root, "title", rememberedTitles[i]);
            string tmp = path + ".tmp";
            document.Save(tmp);
            if(File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static void AppendItem(XmlDocument document, XmlElement root, string name, string text)
        {
            XmlElement node = document.CreateElement(name);
            node.InnerText = text;
            root.AppendChild(node);
        }

        static string MemoryPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UnifiedNameLabels", "dept-name-pair-lists.xml");
        }
    }
}
